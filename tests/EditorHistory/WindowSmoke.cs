using System.Globalization;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.LogicalTree;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Ensure malformed updates never qualify for activation or escape the staging directory.</summary>
    private static void VerifyUpdateArchive(string root)
    {
        using var buffer = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(buffer, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            foreach (var name in new[] { "Project Forge.exe", "Editor/ProjectForge.Editor.exe", "Editor/ProjectForge.Editor.dll",
                "Editor/ProjectForge.Editor.runtimeconfig.json", "Editor/ProjectForge.Editor.deps.json",
                "Editor/coreclr.dll", "Editor/hostfxr.dll", "Editor/hostpolicy.dll", "Editor/forge_audio.dll", "Engine/forge_abi.dll", "Engine/runtime-files.txt", "forge-build.txt" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("17");
            }
        }
        buffer.Position = 0;
        ForgeUpdater.Extract(buffer, Path.Combine(root, "Версия 17"), 17);
        buffer.Position = 0;
        try
        {
            ForgeUpdater.Extract(buffer, Path.Combine(root, "Версия 18"), 18);
            throw new Exception("Wrong build number accepted");
        }
        catch (InvalidDataException) { }
        using var malformed = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(malformed, System.IO.Compression.ZipArchiveMode.Create, true))
            zip.CreateEntry("../escaped-update.txt");
        malformed.Position = 0;
        try
        {
            ForgeUpdater.Extract(malformed, Path.Combine(root, "Invalid"), 17);
            throw new Exception("Traversal accepted");
        }
        catch (IOException) { }
        if (File.Exists(Path.Combine(root, "escaped-update.txt"))) throw new Exception("Update escaped staging");
    }

    /// <summary>Exercise camera framing, draft validation, editor undo and deterministic simulation timing.</summary>
    private void VerifyCameraOptions(SceneCamera original)
    {
        var profile = new CameraProfile(10, -20, 40, 20, 0.5);
        var viewport = new Size(200, 100);
        var center = profile.Track(new Point(0, 0), null, viewport, 1, 0);
        if (center != new Point(10, -20) ||
            profile.Track(new Point(15, 8), center, viewport, 1, 0.5) != center ||
            profile.Track(new Point(100, 0), center, viewport, 1, 0) != center)
            throw new Exception("Camera dead zone / no simulation step");
        var halfway = profile.Track(new Point(100, 0), center, viewport, 1, 0.5);
        var quarter = profile.Track(new Point(100, 0), center, viewport, 1, 0.25);
        var split = profile.Track(new Point(100, 0), quarter, viewport, 1, 0.25);
        if (Math.Abs(halfway.X - 50) > 1e-8 || Math.Abs(halfway.X - split.X) > 1e-8)
            throw new Exception("Camera frame-rate dependent");
        var limited = profile with { Limited = true, Left = -300, Right = 300, Top = -20, Bottom = 40 };
        if (limited.Track(new Point(900, 80), null, viewport, 1, 0) != new Point(200, 10) ||
            limited.Track(new Point(-900, 80), null, viewport, 2, 0) != new Point(-250, 15))
            throw new Exception("Camera world limits");
        var baseline = _currentScene;
        if (!Application.Current!.Resources.TryGetResource("CameraHeading", null, out var heading) ||
            heading as string != EditorLocalization.Get("CameraHeading"))
            throw new Exception("Untranslated camera inspector");
        OnCameraPreset(new Button { Tag = "platform" }, new RoutedEventArgs());
        OnCameraBounds(this, new RoutedEventArgs());
        if (!ReferenceEquals(baseline, _currentScene) || CameraGuideCanvas.Children.Count != 3)
            throw new Exception("Camera framing draft");
        foreach (var (index, aspect) in new[] { (1, 4.0 / 3), (2, 1.0), (3, 9.0 / 16), (4, 21.0 / 9), (0, 16.0 / 9) })
        {
            CamAspect.SelectedIndex = index;
            DrawCameraGuide();
            var frame = CameraGuideCanvas.Children.OfType<Border>().Single(b => b.BorderBrush == Avalonia.Media.Brushes.DeepSkyBlue);
            if (Math.Abs(frame.Width / frame.Height - aspect) > 1e-8 || !ReferenceEquals(baseline, _currentScene))
                throw new Exception("Incorrect or destructive camera guide format");
        }
        CamLeft.Text = "99999";
        OnCameraClick(AssignCamera, new RoutedEventArgs());
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Inverted camera bounds accepted");
        CamLeft.Text = "-2000";
        CamRight.Text = "2000";
        CamHalfLife.Text = "0,25";
        OnCameraClick(AssignCamera, new RoutedEventArgs());
        if (SceneCamera.Read(_currentScene).Profile is not { Limited: true, HalfLife: 0.25, OffsetY: -48 })
            throw new Exception("Camera draft assignment");
        CamGuide.IsChecked = false;
        CameraOptions.IsExpanded = false;
        MoveHistory(false);
        if (SceneCamera.Read(_currentScene) != original) throw new Exception("Camera options undo");
    }

    /// <summary>Save a rendered diagnostic view only during the dedicated Windows screenshot run.</summary>
    private static void CaptureTestWindow(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS") != "1") return;
        Directory.CreateDirectory("out/editor-views");
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
        bitmap.Render(window);
        bitmap.Save($"out/editor-views/{name}.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    /// <summary>Captures only the temporary test window on the dedicated Windows CI runner.</summary>
    private void CaptureEditorView(string name) => CaptureTestWindow(this, name);

    /// <summary>Check both editor validation and direct JSON graph compilation for camera commands.</summary>
    private static void VerifyGraphCameraValidation(SceneGraphDraft draft, Guid zoom, Guid follow)
    {
        foreach (var invalid in new[] { 14, 401 })
        {
            try
            {
                draft.SetProperties(zoom, "", null, invalid);
                throw new Exception("Out-of-range zoom accepted in the editor");
            }
            catch (InvalidOperationException) { }
            Reject(zoom, "percent", JsonSerializer.SerializeToElement(invalid), "GRAPH_TYPE");
        }
        Reject(follow, "entity_id", JsonSerializer.SerializeToElement(Guid.NewGuid()), "GRAPH_REFERENCE");

        // Bypass the inspector to simulate an edited .forgeGraph on disk.
        void Reject(Guid id, string field, JsonElement value, string expected)
        {
            var graph = draft.Document;
            var altered = graph with { Nodes = graph.Nodes.Select(n => n.Id != id ? n : n with
                { Properties = new Dictionary<string, JsonElement>(n.Properties) { [field] = value } }).ToArray() };
            var entity = graph.Nodes.Single(n => n.Id == follow).Properties["entity_id"].GetGuid();
            try
            {
                GraphCompiler.Compile(altered, sceneEntities: new HashSet<Guid> { entity });
                throw new Exception("Invalid camera node compiled");
            }
            catch (GraphDiagnosticException error) when (error.Code == expected && error.NodeId == id) { }
        }
    }

    /// <summary>Validates automatic cleanup against solid islands, enclosed holes and diagonal escape paths.</summary>
    private static void VerifyMaskOperations()
    {
        foreach (int n in new[] { 16, 32, 64, 128 })
        {
            var source = new string('0', n * n).ToCharArray();
            for (int y = 2; y <= 8; y++) Array.Fill(source, '1', y * n + 2, 7);
            source[4 * n + 4] = '0';
            source[^1] = '1';
            var clean = MaskOperations.Apply(source, MaskOperation.CleanSpecks);
            if (source[^1] != '1' || clean[^1] != '0' || clean.Count(c => c == '1') != 48 ||
                !clean.SequenceEqual(MaskOperations.Apply(source, MaskOperation.KeepLargest)))
                throw new Exception("Clean islands");
            var filled = MaskOperations.Apply(clean, MaskOperation.FillHoles);
            if (filled.Count(c => c == '1') != 49 ||
                MaskOperations.Apply(filled, MaskOperation.GrowShape).Count(c => c == '1') != 81 ||
                MaskOperations.Apply(filled, MaskOperation.ShrinkShape).Count(c => c == '1') != 25)
                throw new Exception("Morphology");
            clean[2 * n + 2] = clean[3 * n + 3] = '0';
            if (!MaskOperations.Apply(clean, MaskOperation.FillHoles).SequenceEqual(clean))
                throw new Exception("Open diagonal passage filled");
            foreach (var op in new[] { MaskOperation.FlipHorizontal, MaskOperation.FlipVertical, MaskOperation.InvertCells })
                if (!MaskOperations.Apply(MaskOperations.Apply(source, op), op).SequenceEqual(source))
                    throw new Exception("Mask reflection");
        }
    }

    /// <summary>Checks concave outlines, subtracting holes, the live mask dialog and prefab persistence.</summary>
    private async Task VerifyMaskEditorAsync(ForgeProjectManifest project, ForgeSceneEntity robot)
    {
        var cells = new string('0', 1024).ToCharArray();
        StampPolygon(cells, [new(0,0), new(32,0), new(32,8), new(12,8), new(12,32), new(0,32)], false);
        StampPolygon(cells, [new(2,2), new(6,2), new(6,6), new(2,6)], true);
        if (cells[31] != '1' || cells[31 * 32] != '1' || cells[1023] != '0' || cells[3 * 32 + 3] != '0')
            throw new Exception("Concave polygon mask");
        VerifyMaskOperations();
        var fine = SceneBox2D.ResizeMask(new string(cells), 128);
        if (SceneBox2D.ResizeMask(fine, 32) != new string(cells)) throw new Exception("Mask round trip");
        foreach (var size in new[] { 16, 32, 64, 128 })
        {
            var draft = new string('0', size * size).ToCharArray();
            StampRegion(draft, 5, 5, 1, 1, false, false);
            StampRegion(draft, 2, 2, 4, 4, false, true);
            if (!FloodMask(draft, 3, 3, false) || FloodMask(draft, 3, 3, false) ||
                draft.Count(c => c == '1') != 25) throw new Exception("Enclosed fill");
            draft[0] = '1';
            draft[size - 1] = '1';
            FloodMask(draft, 1, 1, true);
            if (draft.Count(c => c == '1') != 2) throw new Exception("Diagonal leak");
            Array.Fill(draft, '0');
            StampRegion(draft, 0, 0, 4, 4, true, false);
            if (draft.Count(c => c == '1') != 21) throw new Exception("Ellipse");
            StampRegion(draft, 4, 4, 0, 0, true, true);
            FloodMask(draft, 0, 0, false);
            if (draft.Contains('0')) throw new Exception("Full fill");
            FloodMask(draft, 0, 0, true);
            PaintDisk(draft, 0, 0, 2, false);
            if (draft.Count(c => c == '1') != 6 || draft[size - 1] != '0') throw new Exception("Clipped brush");
            PaintDisk(draft, 0, 0, 1, true);
            if (draft.Count(c => c == '1') != 3) throw new Exception("Clipped erase");
            var shape = new SceneBox2D(size, size, new string(draft));
            if (SceneBox2D.Read(SceneBox2D.Write(robot, shape)) != shape) throw new Exception("Mask version");
            var parts = shape.Parts(ForgeTransform2D.Default);
            if (Math.Abs(parts.Sum(b => b.HalfX * b.HalfY * 4) - 3) > 1e-6) throw new Exception("Mask area");
        }
        var custom = SceneBox2D.Write(robot, new SceneBox2D(64, 64, fine, -3.5, 6, 8, 3, true));
        var file = await _projectService.CreatePrefabAsync(project, "MaskTest", custom);
        var saved = await _projectService.InstantiatePrefabAsync(project, file);
        if (SceneBox2D.Read(saved) != SceneBox2D.Read(custom)) throw new Exception("Mask prefab");
        var bitmap = GetSpriteBitmap(SceneSpriteAnimation.EditorSprite(robot)!)!;
        var animationFrames = SceneAnimationLibrary.AllFrames(robot).Distinct(StringComparer.Ordinal).ToArray();
        if (animationFrames.Length < 2) throw new Exception("Animation mask test needs multiple frames");
        var union = SceneBox2D.FromAnimationAlpha(animationFrames, LoadSpriteBitmap, 64, 128);
        // The robot's two poses may share a silhouette. Check differing asset shapes too.
        var diverse = animationFrames.Concat(new[] { "Assets/Sprites/beacon.png", "Assets/Sprites/crystal.png" }).ToArray();
        var diverseUnion = SceneBox2D.FromAnimationAlpha(diverse, LoadSpriteBitmap, 64, 128);
        var common = SceneBox2D.FromAnimationAlpha(diverse, LoadSpriteBitmap, 64, 128, intersection: true);
        var frameMasks = diverse.Select(path =>
        {
            using var decoded = LoadSpriteBitmap(path)!;
            return SceneBox2D.FromAlpha(decoded, 64, 128);
        }).ToArray();
        if (diverseUnion == common || Enumerable.Range(0, diverseUnion.Length).Any(i =>
            (diverseUnion[i] == '1') != frameMasks.Any(frame => frame[i] == '1') ||
            (common[i] == '1') != frameMasks.All(frame => frame[i] == '1')))
            throw new Exception("Animation mask exact union/intersection");
        try { SceneBox2D.FromAnimationAlpha(animationFrames.Append("Assets/Sprites/missing.png"), LoadSpriteBitmap, 64, 128); throw new Exception("Missing frame accepted"); }
        catch (InvalidDataException) { }
        var pending = EditMask(bitmap, null, true, 1, 128, animationFrames);
        await Task.Delay(250);
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime app)
            throw new Exception("Mask test requires a desktop application");
        var window = app.Windows.Single(w => w != this);
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "CommitMask");
        if (!button.IsEnabled) throw new Exception("Empty automatic mask");
        var modeSelector = window.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == "MaskTool");
        if (modeSelector.SelectedIndex != 0 || modeSelector.ItemCount != 5) throw new Exception("Mask tools");
        foreach (int toolIndex in new[] { 1, 2, 3, 4, 0 }) modeSelector.SelectedIndex = toolIndex;
        // A bulk edit must be reversible without losing the generated silhouette.
        void ClickMaskTool(string name)
        {
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        ClickMaskTool("MaskAnimationUnion");
        if (!button.IsEnabled) throw new Exception("Animation union unavailable");
        ClickMaskTool("MaskAnimationIntersection");
        ClickMaskTool("UndoStroke");
        if (!button.IsEnabled) throw new Exception("Animation union undo");
        ClickMaskTool("ClearShape");
        if (button.IsEnabled) throw new Exception("Cleared mask accepted");
        ClickMaskTool("UndoStroke");
        if (!button.IsEnabled) throw new Exception("Undo mask edit");
        ClickMaskTool("RedoStroke");
        if (button.IsEnabled) throw new Exception("Redo mask edit");
        ClickMaskTool("UndoStroke");
        if (Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS") == "1")
        {
            using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
            image.Render(window);
            image.Save("out/editor-views/collider.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (await pending != union) throw new Exception("Apply animation union mask");
    }

    /// <summary>Exercises the saved shape, inspector undo, a transparent passage and fast native preview input.</summary>
    private void VerifyCollisionPreview(string directory, ForgeSceneEntity robot)
    {
        if (SceneBox2D.Read(robot) is not { Width: 40 }) throw new Exception("Saved collider");
        var sprite = GetSpriteBitmap(SceneSpriteAnimation.EditorSprite(robot)!)!;
        var alpha = SceneBox2D.FromAlpha(sprite, 64);
        if (!alpha.Contains('1') || !alpha.Contains('0')) throw new Exception("Sprite alpha mask");
        RefreshHierarchy(robot.Id);
        var baseline = _currentScene;
        ColliderW.Text = "12,5";
        OnColliderClick(ColliderRect, new RoutedEventArgs());
        if (SceneBox2D.Read(_currentScene!.Entities.Single(e => e.Id == robot.Id))?.Width != 12.5)
            throw new Exception("Collider inspector");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Collider undo");
        ColliderOffsetX.Text = "-2,5";
        ColliderOffsetY.Text = "4";
        ColliderLayerChoice.SelectedIndex = 2;
        foreach (var toggle in CollisionFilters()) toggle.IsChecked = false;
        ColliderFilter2.IsChecked = true;
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        var edited = _currentScene!.Entities.Single(e => e.Id == robot.Id);
        if (SceneBox2D.Read(edited) is not { OffsetX: -2.5, OffsetY: 4, Layer: 3, CollidesWith: 2 } ||
            edited.Components.Single(c => c.TypeId == SceneBox2D.TypeId).SchemaVersion != 2)
            throw new Exception("Collider offsets and layer inspector");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Collider settings undo");
        MoveHistory(true);
        if (SceneBox2D.Read(_currentScene!.Entities.Single(e => e.Id == robot.Id)) != SceneBox2D.Read(edited))
            throw new Exception("Collider settings redo");
        MoveHistory(false);
        ColliderTrigger.IsChecked = true;
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        var triggerEdited = _currentScene!.Entities.Single(e => e.Id == robot.Id);
        if (SceneBox2D.Read(triggerEdited) is not { IsTrigger: true } ||
            triggerEdited.Components.Single(c => c.TypeId == SceneBox2D.TypeId).SchemaVersion != 4)
            throw new Exception("Trigger inspector");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || ColliderTrigger.IsChecked == true)
            throw new Exception("Trigger undo");
        MovingPlatform.IsChecked = true;
        TravelXInput.Text = "0";
        TravelYInput.Text = "0";
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Empty route");
        TravelXInput.Text = "-40,5";
        TravelTimeInput.Text = "2,5";
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        if (SceneBox2D.Read(_currentScene!.Entities.Single(e => e.Id == robot.Id)) is not { TravelX: -40.5, TravelSeconds: 2.5 })
            throw new Exception("Platform inspector");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || MovingPlatform.IsChecked == true)
            throw new Exception("Platform undo");
        ColliderDynamic.IsChecked = true;
        BodyPlatformInput.IsChecked = true;
        BodyJumpInput.Text = "7,5";
        BodyLockInput.IsChecked = true;
        OnBodyPreset(new Button { Tag = "rubber" }, new RoutedEventArgs());
        if (!BoxOffset(BodyBounceInput.Text, out var presetBounce) || presetBounce != 0.85)
            throw new Exception("Rubber preset");
        BodyDensityInput.Text = "2,5";
        BodyGravityInput.Text = "-1";
        BodyFrictionInput.Text = "0,25";
        BodyBounceInput.Text = "1.1";
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Invalid restitution accepted");
        BodyBounceInput.Text = "0.75";
        BodyAngularDampingInput.Text = "101";
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Invalid damping accepted");
        BodyAngularDampingInput.Text = "3,5";
        BodyLinearDampingInput.Text = "2";
        BodyInitialVelocityXInput.Text = "-125,5";
        BodyInitialVelocityYInput.Text = "25";
        BodyInitialAngularVelocityInput.Text = "5";
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Locked angular velocity accepted");
        BodyInitialAngularVelocityInput.Text = "0";
        OnColliderClick(ColliderApply, new RoutedEventArgs());
        if (SceneBox2D.Read(_currentScene!.Entities.Single(e => e.Id == robot.Id)) is not { Dynamic: true, Density: 2.5, Friction: 0.25, Gravity: -1, Bounce: 0.75, FixedRotation: true, Platformer: true, JumpSpeed: 7.5, LinearDamping: 2, AngularDamping: 3.5, InitialVelocityX: -125.5, InitialVelocityY: 25 })
            throw new Exception("Dynamic inspector");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || ColliderDynamic.IsChecked == true)
            throw new Exception("Dynamic undo");
        var origin = new ForgeTransform2D(0, 0, 0, 1, 1);
        var body = new SceneBox2D(4, 4).Parts(origin);
        var gap = new string('1', 384) + new string('0', 256) + new string('1', 384);
        var gate = new SceneBox2D(32, 32, gap).Parts(origin with { PositionX = 50 });
        if (gate.Length != 2 || WorldBox.Move(body, gate, new Vector(0, 0), new Vector(150, 0)).X != 150)
            throw new Exception("Transparent passage");
        if (Math.Abs(WorldBox.Move(body, gate, new Vector(0, 8), new Vector(150, 0)).X - 32) > 1e-6)
            throw new Exception("Solid mask cells");
        var wall = new SceneBox2D(1, 100).Parts(origin with { PositionX = 50 });
        var obstacles = Enumerable.Range(0, 256).SelectMany(j =>
            new SceneBox2D(3, 5).Parts(new ForgeTransform2D(j % 16 * 23 + 15, j / 16 * 17 - 120, j * 7, 1, 1))).ToArray();
        var index = new CollisionIndex(obstacles);
        for (int j = 0; j < 80; j++)
        {
            var start = new Vector(-20, j * 3 - 120);
            var delta = new Vector(260, 37 - j);
            var direct = WorldBox.Move(body, obstacles, start, delta);
            var accelerated = WorldBox.Move(body, obstacles, start, delta, index);
            if ((direct - accelerated).Length > 1e-6) throw new Exception("Collision index disagreement");
        }
        var slide = WorldBox.Move(body, wall, default, new Vector(150, 30));
        if (Math.Abs(slide.X - 47.5) > 1e-6 || Math.Abs(slide.Y - 30) > 1e-6)
            throw new Exception("Thin wall slide");
        var rotated = new SceneBox2D(100, 1).Parts(new ForgeTransform2D(50, 0, 90, 1, 2));
        if (Math.Abs(WorldBox.Move(body, rotated, default, new Vector(150, 0)).X - 47) > 1e-6)
            throw new Exception("Rotated scaled collider");
        var player = SceneBox2D.Write(ForgeSceneTransform2D.Write(robot, origin), new SceneBox2D(4, 4));
        var obstacle = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), Name = "Wall", Enabled = true }, origin with { PositionX = 50 }), new SceneBox2D(1, 100));
        // A v1 shape retains the original centered, all-layers behavior.
        if (SceneBox2D.Read(player) is not { OffsetX: 0, OffsetY: 0, Layer: 1, CollidesWith: 255 })
            throw new Exception("Legacy collider defaults");
        var rotatedOffset = new SceneBox2D(4, 4, null, 3, -2).Parts(new ForgeTransform2D(50, 20, 90, 2, 3))[0];
        if (Math.Abs(rotatedOffset.Center.X - 56) > 1e-6 || Math.Abs(rotatedOffset.Center.Y - 26) > 1e-6)
            throw new Exception("Scaled and rotated local collider offset");
        var playerShape = new SceneBox2D(4, 4, null, 5, 0, 1, 2);
        var wallShape = new SceneBox2D(1, 100, null, 4, 0, 2, 1);
        // Execute actual fixed-step preview movement in separate Worlds to verify reciprocal filtering.
        double Move(ForgeSceneEntity moving, ForgeSceneEntity target)
        {
            using var sim = new EngineRuntimeService(directory, [moving, target]);
            sim.ConfigureMovement(moving, 10000, "WASD");
            sim.SetPaused(true);
            sim.SetPreviewFocus(true);
            sim.SetMovementKey(3, true);
            sim.Step();
            sim.Step();
            return sim.CaptureSnapshot().Single(e => e.Id == moving.Id).Transform.PositionX;
        }
        if (Math.Abs(Move(player, obstacle) - 47.5) > 1e-6)
            throw new Exception("F5 high speed wall collision");
        var moving = SceneBox2D.Write(player, playerShape);
        var target = SceneBox2D.Write(obstacle, wallShape);
        if (Math.Abs(Move(moving, target) - 46.5) > 1e-6)
            throw new Exception("F5 local offset contact");
        if (Move(moving, SceneBox2D.Write(obstacle, wallShape with { CollidesWith = 0 })) < 300 ||
            Move(SceneBox2D.Write(player, playerShape with { CollidesWith = 1 }), target) < 300)
            throw new Exception("F5 reciprocal layer filtering");
        try
        {
            _ = SceneBox2D.Write(player, playerShape with { CollidesWith = 256 });
            throw new Exception("Invalid filter accepted");
        }
        catch (InvalidDataException) { }
        VerifyTriggerPreview(directory, player, obstacle);
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") == "1")
        {
            VerifyContactSdk(directory);
            VerifyRaycastSdk(directory);
            VerifyAreaSdk(directory);
            var falling = SceneBox2D.Write(player, new SceneBox2D(20, 20, Dynamic: true, Density: 2.5, FixedRotation: true, Platformer: true, JumpSpeed: 7.5));
            var floor = SceneBox2D.Write(ForgeSceneTransform2D.Write(obstacle, origin with { PositionY = 100 }),
                new SceneBox2D(300, 20));
            var sensor = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                { Id = Guid.NewGuid(), Name = "Sensor", Enabled = true }, origin with { PositionY = 40 }),
                new SceneBox2D(100, 4, IsTrigger: true));
            var movingFloor = SceneBox2D.Write(floor, new SceneBox2D(300, 20, TravelX: 40, TravelSeconds: 2));
            using (var lift = new EngineRuntimeService(directory, [falling, movingFloor]))
            {
                lift.ConfigureMovement(falling, 100, "WASD");
                var liftProbe = new NativeBehaviourProbe();
                lift.AttachTrustedBehaviour(movingFloor.Id, liftProbe);
                if (!liftProbe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var liftBody) ||
                    liftBody.Motion != ProjectForge.GameSdk.PhysicsMotion2D.Kinematic || liftBody.Mass != 0)
                    throw new Exception("SDK kinematic body snapshot");
                // Inspect live ECS poses rather than the planned path.
                double FloorX() => lift.CaptureSnapshot().Single(e => e.Id == floor.Id).Transform.PositionX;
                for (int batch = 0; batch < 24; batch++) lift.Update(5.0 / 60);
                if (Math.Abs(FloorX() - 40) > 0.02) throw new Exception($"Platform endpoint {FloorX()}");
                lift.SetPaused(true);
                // Paused worlds only accept manual steps. Inspect the frozen pose across frame intervals.
                System.Threading.Thread.Sleep(50);
                if (Math.Abs(FloorX() - 40) > 0.02) throw new Exception("Platform pause");
                for (int tick = 0; tick < 60; tick++) lift.Step();
                if (Math.Abs(FloorX() - 20) > 0.02) throw new Exception("Platform return");
                lift.SetPreviewFocus(true);
                lift.SetJumpKey(true);
                lift.Step();
                if (lift.PlayerBodyState().Y > -7) throw new Exception("Platform jump");
                for (int tick = 1; tick < 60; tick++) lift.Step();
                if (Math.Abs(FloorX()) > 0.02) throw new Exception("Platform drift");
            }
            var shelf = SceneBox2D.Write(sensor, new SceneBox2D(150, 6, OneWay: true));
            var below = ForgeSceneTransform2D.Write(falling, origin with { PositionY = 80 });
            using (var pass = new EngineRuntimeService(directory, [below, floor, shelf]))
            {
                pass.ConfigureMovement(below, 100, "WASD");
                pass.SetPaused(true);
                pass.SetPreviewFocus(true);
                double Y() => pass.CaptureSnapshot().Single(e => e.Id == below.Id).Transform.PositionY;
                for (int tick = 0; tick < 10; tick++) pass.Step();
                pass.SetJumpKey(true);
                pass.Step();
                pass.SetJumpKey(false);
                for (int tick = 0; tick < 42; tick++) pass.Step();
                if (Y() >= 10) throw new Exception($"Blocked below shelf: {Y()}");
                for (int tick = 0; tick < 80; tick++) pass.Step();
                if (Math.Abs(Y() - 27) > 2) throw new Exception($"One-way landing: {Y()}");
                pass.SetMovementKey(2, true);
                pass.SetJumpKey(true);
                pass.Step();
                if (pass.PlayerBodyState().Y < 1) throw new Exception($"Drop velocity {pass.PlayerBodyState().Y}");
                pass.SetJumpKey(false);
                pass.SetMovementKey(2, false);
                for (int tick = 0; tick < 50; tick++) pass.Step();
                if (Math.Abs(Y() - 80) > 2) throw new Exception($"Drop through: {Y()}");
            }
            using var physics = new EngineRuntimeService(directory, [falling, floor, sensor]);
            physics.ConfigureMovement(falling, 100, "WASD");
            var bodyProbe = new NativeBehaviourProbe();
            physics.AttachTrustedBehaviour(falling.Id, bodyProbe);
            if (!bodyProbe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var initialBody) ||
                initialBody.Motion != ProjectForge.GameSdk.PhysicsMotion2D.Dynamic ||
                Math.Abs(initialBody.Mass - .4) > .001 || initialBody.Speed != 0 ||
                bodyProbe.Entity.TrySet(initialBody) ||
                !bodyProbe.WorldAccess.TryGetEntity(new(floor.Id), out var floorHandle) ||
                !floorHandle.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var floorBody) ||
                floorBody.Motion != ProjectForge.GameSdk.PhysicsMotion2D.Static || floorBody.Mass != 0 ||
                !bodyProbe.WorldAccess.TryGetEntity(new(sensor.Id), out var sensorHandle) ||
                sensorHandle.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out _))
                throw new Exception("SDK solver body snapshot or read-only guard");
            using (var bodies = bodyProbe.WorldAccess.Query<ProjectForge.GameSdk.PhysicsBody2D>())
            {
                var ids = new List<Guid>();
                foreach (var entity in bodies) ids.Add(entity.Id.Value);
                if (!ids.SequenceEqual(new[] { falling.Id, floor.Id })) throw new Exception("SDK native physics body query");
            }
            physics.SetPaused(true);
            physics.Step();
            physics.SetPaused(false);
            if (physics.Update(1.0 / 60).StepsExecuted != 1) throw new Exception("Box2D live update");
            physics.SetPaused(true);
            if (physics.CaptureSnapshot().Single(e => e.Id == player.Id).Transform.PositionY <= 0)
                throw new Exception("Box2D gravity");
            for (int tick = 0; tick < 180; tick++) physics.Step();
            if (Math.Abs(physics.CaptureSnapshot().Single(e => e.Id == player.Id).Transform.PositionY - 80) > 2)
                throw new Exception("Box2D floor");
            if (Math.Abs(physics.PlayerBodyState().Mass - 0.4) > 0.001) throw new Exception("Box2D density");
            if (!physics.DrainTriggerEvents().Events.SequenceEqual(new PreviewTriggerEvent[] { new(sensor.Id, true), new(sensor.Id, false) }))
                throw new Exception("Dynamic trigger pass");
            physics.SetPreviewFocus(true);
            physics.SetMovementKey(3, true);
            physics.Step();
            if (physics.PlayerBodyState().X < 1) throw new Exception("Dynamic key");
            var liveBody = bodyProbe.Entity.Get<ProjectForge.GameSdk.PhysicsBody2D>();
            var nativeBody = physics.PlayerBodyState();
            if (liveBody.VelocityX != nativeBody.X || liveBody.VelocityY != nativeBody.Y ||
                liveBody.AngularVelocity != nativeBody.Angular || liveBody.Mass != nativeBody.Mass ||
                liveBody.Speed < 1 || initialBody.Speed != 0)
                throw new Exception("SDK physics snapshot did not read live native solver");
            physics.SetPreviewFocus(false);
            physics.Step();
            if (Math.Abs(physics.PlayerBodyState().X) > 0.2) throw new Exception("Dynamic focus release");
            physics.SetPreviewFocus(true);
            physics.SetMovementKey(0, true);
            physics.SetJumpKey(true);
            physics.Step();
            float launch = physics.PlayerBodyState().Y;
            if (launch > -7 || launch < -7.6f) throw new Exception($"Launch velocity {launch}");
            physics.SetJumpKey(false);
            physics.SetJumpKey(true);
            physics.Step();
            if (physics.PlayerBodyState().Y <= launch) throw new Exception("Air jump");
            for (int tick = 0; tick < 120; tick++) physics.Step();
            if (Math.Abs(physics.PlayerBodyState().Y) > 0.1) throw new Exception("Held jump repeated");
            if (ForgeSceneTransform2D.Read(falling).PositionY != 0) throw new Exception("Preview mutated scene");
        }
        RefreshHierarchy();
    }

    private sealed class NativeContactProbe : ProjectForge.GameSdk.GameBehaviour
    {
        internal readonly List<(bool Begin, Guid Other)> Edges = [];
        protected override void OnSolidContactBegin(ProjectForge.GameSdk.Entity other) => Edges.Add((true, other.Id.Value));
        protected override void OnSolidContactEnd(ProjectForge.GameSdk.Entity other) => Edges.Add((false, other.Id.Value));
    }

    private sealed class NativeSensorProbe : ProjectForge.GameSdk.GameBehaviour
    {
        internal readonly List<(bool Entered, Guid Visitor)> Edges = [];
        protected override void OnSensorEnter(ProjectForge.GameSdk.Entity visitor) => Edges.Add((true, visitor.Id.Value));
        protected override void OnSensorExit(ProjectForge.GameSdk.Entity visitor) => Edges.Add((false, visitor.Id.Value));
    }

    /// <summary>Check the native SDK segment query, sensor filters, ignored entities and live solver poses.</summary>
    private static void VerifyRaycastSdk(string directory)
    {
        ForgeSceneEntity Create(string name, double x, double y, SceneBox2D shape) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                { Id = Guid.NewGuid(), Name = name, Enabled = true }, new ForgeTransform2D(x, y, 0, 1, 1)), shape);
        var rider = Create("Rider", 150, 100, new SceneBox2D(20, 20, Dynamic: true, FixedRotation: true));
        var solid = Create("Solid", 40, 0, new SceneBox2D(20, 20, Layer: 2));
        var sensor = Create("Sensor", 20, 0, new SceneBox2D(10, 10, Layer: 3, IsTrigger: true));
        using var physics = new EngineRuntimeService(directory, [rider, solid, sensor]);
        physics.ConfigureMovement(rider, 100, "WASD");
        physics.SetPaused(true);
        var probe = new NativeBehaviourProbe();
        physics.AttachTrustedBehaviour(rider.Id, probe);
        var world = probe.WorldAccess;
        if (System.Runtime.InteropServices.Marshal.SizeOf<PhysicsRay>() != 56 ||
            System.Runtime.InteropServices.Marshal.SizeOf<PhysicsRayHit>() != 48 ||
            !world.TryGetEntity(new(solid.Id), out var solidHandle) ||
            !world.TryGetEntity(new(sensor.Id), out var sensorHandle))
            throw new Exception("Native ray ABI or fixture");
        var segment = new ProjectForge.GameSdk.Raycast2DQuery(0, 0, 100, 0);
        void Expect(ProjectForge.GameSdk.Raycast2DQuery query, Guid entity, double x, float fraction)
        {
            if (!world.TryRaycast2D(in query, out var hit) || !hit.HasHit || !hit.Entity.IsValid ||
                hit.Entity.Id.Value != entity || Math.Abs(hit.X - x) > .02 || Math.Abs(hit.Y) > .02 ||
                Math.Abs(hit.NormalX + 1) > .001 || Math.Abs(hit.NormalY) > .001 || Math.Abs(hit.Fraction - fraction) > .001)
                throw new Exception($"Native ray mismatch: {hit}");
        }
        Expect(segment, solid.Id, 30, .30f);
        Expect(segment with { IncludeSensors = true }, sensor.Id, 15, .15f);
        Expect(segment with { IncludeSensors = true, Ignore = sensorHandle }, solid.Id, 30, .30f);
        Expect(segment with { IncludeSensors = true, Mask = 2 }, solid.Id, 30, .30f);
        Expect(segment with { IncludeSensors = true, Mask = 4 }, sensor.Id, 15, .15f);
        if (!world.TryRaycast2D(segment with { Ignore = solidHandle }, out var miss) || miss != default ||
            !world.TryRaycast2D(segment with { Mask = 0 }, out miss) || miss != default ||
            !world.TryRaycast2D(segment with { StartX = 40 }, out miss) || miss != default)
            throw new Exception("Native ray completed miss or initial overlap");
        var vertical = new ProjectForge.GameSdk.Raycast2DQuery(150, 0, 150, 400);
        if (!world.TryRaycast2D(vertical, out var before) || !before.HasHit ||
            before.Entity.Id.Value != rider.Id || Math.Abs(before.Y - 90) > .02)
            throw new Exception("Native ray initial live pose");
        for (int tick = 0; tick < 30; tick++) physics.Step();
        if (!world.TryRaycast2D(vertical, out var after) || !after.HasHit ||
            after.Entity.Id.Value != rider.Id || after.Y <= before.Y + 5)
            throw new Exception("Native ray did not follow live physics pose");
        // Engine ABI supports only one active engine session per process.
        physics.Dispose();
        if (world.TryRaycast2D(segment, out miss) || miss != default || solidHandle.IsValid)
            throw new Exception("Disposed native ray world");
        using var legacy = new EngineRuntimeService(directory, [solid, sensor]);
        var legacyProbe = new NativeBehaviourProbe();
        legacy.AttachTrustedBehaviour(solid.Id, legacyProbe);
        if (legacyProbe.WorldAccess.TryRaycast2D(segment, out miss) || miss != default ||
            legacyProbe.WorldAccess.TryRaycast2D(segment with { Ignore = solidHandle }, out miss) || miss != default)
            throw new Exception("Legacy world or stale entity accepted");
    }

    /// <summary>Exercise the managed area SDK against actual geometry, including the paused live world.</summary>
    private static void VerifyAreaSdk(string directory)
    {
        ForgeSceneEntity Create(string name, double x, double y, SceneBox2D shape) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                { Id = Guid.NewGuid(), Name = name, Enabled = true }, new ForgeTransform2D(x, y, 0, 1, 1)), shape);
        var rider = Create("Rider", 150, 100, new SceneBox2D(20, 20, Dynamic: true, FixedRotation: true));
        var solid = Create("Solid", 40, 0, new SceneBox2D(20, 20, Layer: 2));
        var sensor = Create("Sensor", 20, 0, new SceneBox2D(10, 10, Layer: 3, IsTrigger: true));
        var corner = Create("Corner", -20, 20, new SceneBox2D(8, 8, Layer: 2));
        using var physics = new EngineRuntimeService(directory, [rider, solid, sensor, corner]);
        physics.ConfigureMovement(rider, 100, "WASD");
        physics.SetPaused(true);
        var probe = new NativeBehaviourProbe();
        physics.AttachTrustedBehaviour(rider.Id, probe);
        var world = probe.WorldAccess;
        if (System.Runtime.InteropServices.Marshal.SizeOf<PhysicsArea>() != 64 ||
            !world.TryGetEntity(new(solid.Id), out var solidHandle) ||
            !world.TryGetEntity(new(sensor.Id), out var sensorHandle))
            throw new Exception("Native area ABI or fixture");
        var area = new ProjectForge.GameSdk.OverlapArea2DQuery(30, 0, 20, 5);
        ProjectForge.GameSdk.Entity[] output = [probe.Entity, probe.Entity, probe.Entity];
        if (world.TryOverlapArea2D(area, Span<ProjectForge.GameSdk.Entity>.Empty, out int count) || count != 1 ||
            !world.TryOverlapArea2D(area, output, out count) || count != 1 || output[0].Id.Value != solid.Id ||
            !output[1].Equals(probe.Entity) || !output[0].IsValid)
            throw new Exception("Native area solid/initial overlap");
        var both = area with { IncludeSensors = true };
        if (world.TryOverlapArea2D(both, output.AsSpan(0,1), out count) || count != 2 ||
            output[0].Id.Value != solid.Id || !output[1].Equals(probe.Entity) ||
            !world.TryOverlapArea2D(both, output, out count) || count != 2 ||
            !output.Take(count).Select(x => x.Id.Value).ToHashSet().SetEquals([solid.Id, sensor.Id]))
            throw new Exception("Native area sensor/all-or-nothing");
        if (!world.TryOverlapArea2D(both with { Ignore = sensorHandle }, output, out count) || count != 1 ||
            output[0].Id.Value != solid.Id ||
            !world.TryOverlapArea2D(both with { Mask = 4 }, output, out count) || count != 1 ||
            output[0].Id.Value != sensor.Id ||
            !world.TryOverlapArea2D(area with { Mask = 0 }, output, out count) || count != 0)
            throw new Exception("Native area filters");
        var diagonal = new ProjectForge.GameSdk.OverlapArea2DQuery(0, 0, 50, 2, Math.PI / 4);
        if (!world.TryOverlapArea2D(diagonal, output, out count) || count != 0)
            throw new Exception("Native area AABB corner incorrectly accepted");
        var initial = new ProjectForge.GameSdk.OverlapArea2DQuery(150,100,10,10);
        if (!world.TryOverlapArea2D(initial, output, out count) || count != 1 || output[0].Id.Value != rider.Id)
            throw new Exception("Native area initial rider");
        for (int tick = 0; tick < 30; tick++) physics.Step();
        if (!world.TryOverlapArea2D(initial, output, out count) || count != 0)
            throw new Exception("Native area stale pose after F6");
        physics.Dispose();
        if (world.TryOverlapArea2D(area, output, out count) || count != 0 || solidHandle.IsValid)
            throw new Exception("Disposed area world");
        using var legacy = new EngineRuntimeService(directory, [solid,sensor]);
        var legacyProbe = new NativeBehaviourProbe();
        legacy.AttachTrustedBehaviour(solid.Id, legacyProbe);
        if (legacyProbe.WorldAccess.TryOverlapArea2D(area, output, out count) || count != 0 ||
            legacyProbe.WorldAccess.TryOverlapArea2D(area with { Ignore = solidHandle }, output, out count) || count != 0)
            throw new Exception("Legacy world or foreign area ignore");
    }

    /// <summary>Exercises the SDK contact buffer against actual native solver contacts, including a sensor.</summary>
    private static void VerifyContactSdk(string directory)
    {
        ForgeSceneEntity Create(string name, double y, SceneBox2D shape) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), Name = name, Enabled = true }, new ForgeTransform2D(0, y, 0, 1, 1)), shape);
        var falling = Create("Rider", 0, new SceneBox2D(20, 20, Dynamic: true, FixedRotation: true, Platformer: true));
        var floor = Create("Floor", 100, new SceneBox2D(300, 20));
        var sensor = Create("Sensor", 80, new SceneBox2D(100, 4, IsTrigger: true));
        var thinSensor = Create("Thin legacy sensor", 80, new SceneBox2D(.2, 4, IsTrigger: true));
        using var physics = new EngineRuntimeService(directory, [falling, floor, sensor, thinSensor]);
        physics.ConfigureMovement(falling, 100, "WASD");
        var probe = new NativeBehaviourProbe();
        physics.AttachTrustedBehaviour(falling.Id, probe);
        var riderContacts = new NativeContactProbe();
        var floorContacts = new NativeContactProbe();
        physics.AttachTrustedBehaviour(falling.Id, riderContacts);
        physics.AttachTrustedBehaviour(floor.Id, floorContacts);
        var sensorEvents = new NativeSensorProbe();
        var solidSensorEvents = new NativeSensorProbe();
        var thinSensorEvents = new NativeSensorProbe();
        physics.AttachTrustedBehaviour(sensor.Id, sensorEvents);
        physics.AttachTrustedBehaviour(falling.Id, solidSensorEvents);
        physics.AttachTrustedBehaviour(thinSensor.Id, thinSensorEvents);
        if (!probe.WorldAccess.TryGetEntity(new(floor.Id), out var floorHandle) ||
            !probe.WorldAccess.TryGetEntity(new(sensor.Id), out var sensorHandle) ||
            !probe.WorldAccess.TryGetEntity(new(thinSensor.Id), out var thinHandle))
            throw new Exception("SDK solver fixture");
        var visitors = new ProjectForge.GameSdk.Entity[] { floorHandle, sensorHandle };
        if (!sensorHandle.TryGetSensorOverlaps(visitors, out int overlapCount) || overlapCount != 0 ||
            probe.Entity.TryGetSensorOverlaps(visitors, out overlapCount) || overlapCount != 0 ||
            thinHandle.TryGetSensorOverlaps(visitors, out overlapCount) || overlapCount != 0)
            throw new Exception("Initial sensor snapshot / unsupported shapes");
        var solidContacts = new ProjectForge.GameSdk.Entity[] { floorHandle, sensorHandle };
        if (!probe.Entity.TryGetSolidContacts(solidContacts, out int contactCount) || contactCount != 0 ||
            sensorHandle.TryGetSolidContacts(solidContacts, out contactCount) || contactCount != 0)
            throw new Exception("Initial contacts / sensor contract");
        physics.SetPaused(true);
        for (int tick = 0; tick < 180; tick++) physics.Step();
        if (probe.Entity.TryGetSolidContacts(Span<ProjectForge.GameSdk.Entity>.Empty, out contactCount) || contactCount != 1 ||
            !probe.Entity.TryGetSolidContacts(solidContacts, out contactCount) || contactCount != 1 ||
            solidContacts[0].Id.Value != floor.Id || !solidContacts[0].IsValid || solidContacts[1].Id.Value != sensor.Id ||
            !floorHandle.TryGetSolidContacts(solidContacts, out contactCount) || contactCount != 1 ||
            solidContacts[0].Id.Value != falling.Id)
            throw new Exception("SDK solid contacts not sourced from the live solver");
        if (sensorHandle.TryGetSensorOverlaps(Span<ProjectForge.GameSdk.Entity>.Empty, out overlapCount) || overlapCount != 1 ||
            !sensorHandle.TryGetSensorOverlaps(visitors, out overlapCount) || overlapCount != 1 ||
            visitors[0].Id.Value != falling.Id || !visitors[0].IsValid || visitors[1].Id.Value != sensor.Id)
            throw new Exception("SDK sensor overlap not sourced from live solver");
        if (!sensorEvents.Edges.SequenceEqual([(true, falling.Id)]) ||
            solidSensorEvents.Edges.Count != 0 || thinSensorEvents.Edges.Count != 0)
            throw new Exception("SDK sensor enter / unsupported observer");
        if (!riderContacts.Edges.SequenceEqual([(true, floor.Id)]) ||
            !floorContacts.Edges.SequenceEqual([(true, falling.Id)]))
            throw new Exception("SDK solid contact begin or sensor filtering");
        physics.SetPreviewFocus(true);
        physics.SetJumpKey(true); physics.Step(); physics.SetJumpKey(false);
        for (int tick = 0; tick < 12; tick++) physics.Step();
        if (!riderContacts.Edges.SequenceEqual([(true, floor.Id), (false, floor.Id)]) ||
            !floorContacts.Edges.SequenceEqual([(true, falling.Id), (false, falling.Id)]))
            throw new Exception("SDK solid contact end");
        if (!sensorHandle.TryGetSensorOverlaps(visitors, out overlapCount) || overlapCount != 0)
            throw new Exception("SDK sensor departure");
        if (!sensorEvents.Edges.SequenceEqual([(true, falling.Id), (false, falling.Id)]))
            throw new Exception("SDK sensor exit");
        physics.SetPaused(false);
        for (int frame = 0; frame < 60; frame++) physics.Update(3.0 / 60);
        if (!riderContacts.Edges.SequenceEqual([(true, floor.Id), (false, floor.Id), (true, floor.Id)]) ||
            !floorContacts.Edges.SequenceEqual([(true, falling.Id), (false, falling.Id), (true, falling.Id)]))
            throw new Exception("SDK solid contact catch-up");
        if (!sensorHandle.TryGetSensorOverlaps(visitors, out overlapCount) || overlapCount != 1 || visitors[0].Id.Value != falling.Id)
            throw new Exception("SDK sensor reentry");
        if (!sensorEvents.Edges.SequenceEqual([(true, falling.Id), (false, falling.Id), (true, falling.Id)]))
            throw new Exception("SDK sensor catch-up");
        physics.Dispose();
        if (probe.Entity.TryGetSolidContacts(solidContacts, out contactCount) || contactCount != 0 ||
            sensorHandle.TryGetSensorOverlaps(visitors, out overlapCount) || overlapCount != 0)
            throw new Exception("Disposed solver snapshot");
    }

    /// <summary>Checks health serialization, repeated damage, one-shot healing and fresh-session reset.</summary>
    private static void VerifyHealthPreview(string directory, ForgeSceneEntity player, ForgeSceneEntity zone)
    {
        ForgeSceneEntity HealthZone(double x, int action, int amount) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(zone with { Id = Guid.NewGuid() },
                new ForgeTransform2D(x, 0, 0, 1, 1)),
                new SceneBox2D(2, 20, IsTrigger: true, TriggerAction: action, TriggerAmount: amount));

        var damage = HealthZone(50, 4, 60);
        var medicine = HealthZone(110, 5, 80);
        var fatal = HealthZone(170, 4, 100);
        var fullHealthMedicine = HealthZone(20, 5, 25);
        var serialized = System.Text.Json.JsonSerializer.Serialize(damage);
        var restored = System.Text.Json.JsonSerializer.Deserialize<ForgeSceneEntity>(serialized)!;
        if (SceneBox2D.Read(restored) is not { IsTrigger: true, TriggerAction: 4, TriggerAmount: 60 })
            throw new Exception("Health zone serialization");
        try
        {
            _ = HealthZone(50, 4, 101);
            throw new Exception("Invalid health amount accepted");
        }
        catch (InvalidDataException) { }
        using (var game = new EngineRuntimeService(directory, [player, damage, medicine, fatal]))
        {
            game.ConfigureMovement(player, 3600, "WASD");
            game.SetPaused(true);
            game.SetPreviewFocus(true);
            game.SetMovementKey(3, true);
            game.Step();
            if (game.PlayerHealth != 40 || game.GameEnded ||
                game.CaptureSnapshot().All(e => e.Id != damage.Id))
                throw new Exception("Damage zone");
            game.Step();
            if (game.PlayerHealth != 100 || game.GameEnded ||
                game.CaptureSnapshot().Any(e => e.Id == medicine.Id) ||
                !game.GameStatus().Contains("100"))
                throw new Exception("Health pickup");
            game.Step();
            if (game.PlayerHealth != 0 || !game.GameLost || game.GameWon)
                throw new Exception("Fatal damage");
        }
        using (var full = new EngineRuntimeService(directory, [player, fullHealthMedicine]))
        {
            full.ConfigureMovement(player, 3600, "WASD");
            full.SetPaused(true);
            full.SetPreviewFocus(true);
            full.SetMovementKey(3, true);
            full.Step();
            if (full.PlayerHealth != 100 || full.CaptureSnapshot().All(e => e.Id != fullHealthMedicine.Id))
                throw new Exception("Health pickup at full health");
        }
        using (var order = new EngineRuntimeService(directory, [player, damage, fullHealthMedicine]))
        {
            order.ConfigureMovement(player, 3600, "WASD");
            order.SetPaused(true);
            order.SetPreviewFocus(true);
            order.SetMovementKey(3, true);
            order.Step();
            if (order.PlayerHealth != 40 || order.CaptureSnapshot().All(e => e.Id != fullHealthMedicine.Id))
                throw new Exception("Swept health actions not in path order");
        }
        using (var retry = new EngineRuntimeService(directory, [player, damage]))
        {
            retry.ConfigureMovement(player, 3600, "WASD");
            if (retry.PlayerHealth != 100 || retry.GameEnded)
                throw new Exception("Fresh health");
            retry.SetPaused(true);
            retry.SetPreviewFocus(true);
            retry.SetMovementKey(3, true);
            retry.Step();
            if (retry.PlayerHealth != 40)
                throw new Exception("Fresh damage");
            retry.SetMovementKey(3, false);
            retry.SetMovementKey(1, true);
            retry.Step();
            if (!retry.GameLost || retry.PlayerHealth != 0)
                throw new Exception("Re-entering the damage zone");
        }
    }

    /// <summary>Restarts an independent world from a checkpoint without consuming authored resources.</summary>
    private static void VerifyCheckpointPreview(string directory, ForgeSceneEntity player, ForgeSceneEntity zone)
    {
        ForgeSceneEntity At(double x, int action) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(zone with { Id = Guid.NewGuid() },
                new ForgeTransform2D(x, 0, 0, 1, 1)),
                new SceneBox2D(2, 20, IsTrigger: true, TriggerAction: action));
        var firstItem = At(25, 1);
        var checkpoint = At(50, 6);
        var secondItem = At(90, 1);
        var hazard = At(150, 2);
        ForgeSceneEntity[] entities = [player, firstItem, checkpoint, secondItem, hazard];
        PreviewCheckpoint? saved;
        using (var game = EngineRuntimeService.StartScene(directory, entities, player, 3600, "WASD"))
        {
            game.SetPaused(true);
            game.SetPreviewFocus(true);
            game.SetMovementKey(3, true);
            game.Step();
            if (game.GameEnded || !game.GameStatus().Contains(EditorLocalization.Get("GameCheckpoint")))
                throw new Exception("Checkpoint activation");
            game.Step();
            game.Step();
            saved = game.RetryCheckpoint;
            if (!game.GameLost || saved == null || saved.Zone != checkpoint.Id ||
                !saved.Collected.SequenceEqual(new[] { firstItem.Id }))
                throw new Exception("Checkpoint progress");
        }
        using (var retry = EngineRuntimeService.StartScene(directory, entities, player, 3600, "WASD", saved))
        {
            var frame = retry.CaptureSnapshot();
            if (retry.GameEnded || retry.PlayerHealth != 100 ||
                frame.Any(e => e.Id == firstItem.Id) || !frame.Any(e => e.Id == secondItem.Id) ||
                Math.Abs(frame.Single(e => e.Id == player.Id).Transform.PositionX - 47) > 0.1)
                throw new Exception("Checkpoint restore");
            retry.SetPaused(true);
            retry.SetPreviewFocus(true);
            retry.SetMovementKey(3, true);
            retry.Step();
            if (retry.CaptureSnapshot().Any(e => e.Id == secondItem.Id))
                throw new Exception("Collect after retry");
        }
        if (ForgeSceneTransform2D.Read(player).PositionX != 0 ||
            SceneBox2D.Read(checkpoint)?.TriggerAction != 6)
            throw new Exception("Checkpoint mutated authored scene");
        using var fresh = EngineRuntimeService.StartScene(directory, entities, player, 3600, "WASD");
        if (fresh.CaptureSnapshot().All(e => e.Id != firstItem.Id) ||
            fresh.GameStatus().Contains(EditorLocalization.Get("GameCheckpoint")))
            throw new Exception("New session kept checkpoint");
    }

    /// <summary>Exercises nonblocking triggers, stationary initial contact, swept crossing and filtered pairs.</summary>
    private static void VerifyTriggerPreview(string directory, ForgeSceneEntity player, ForgeSceneEntity obstacle)
    {
        var zoneShape = new SceneBox2D(2, 20, IsTrigger: true);
        var zone = SceneBox2D.Write(obstacle, zoneShape);
        var pickup = SceneBox2D.Write(zone, zoneShape with { TriggerAction = 1 });
        var finish = SceneBox2D.Write(ForgeSceneTransform2D.Write(zone with { Id = Guid.NewGuid() },
            new ForgeTransform2D(90, 0, 0, 1, 1)), zoneShape with { TriggerAction = 3 });
        using (var game = new EngineRuntimeService(directory, [player, pickup, finish]))
        {
            game.ConfigureMovement(player, 3600, "WASD");
            game.SetPaused(true);
            game.SetPreviewFocus(true);
            game.SetMovementKey(3, true);
            game.Step();
            if (game.GameEnded || game.CaptureSnapshot().Any(item => item.Id == pickup.Id))
                throw new Exception("Pickup state");
            game.Step();
            if (!game.GameWon || game.GameLost) throw new Exception("Finish after pickup");
        }
        using (var danger = new EngineRuntimeService(directory, [player, SceneBox2D.Write(zone, zoneShape with { TriggerAction = 2 })]))
        {
            danger.ConfigureMovement(player, 3600, "WASD");
            danger.SetPaused(true);
            danger.SetPreviewFocus(true);
            danger.SetMovementKey(3, true);
            danger.Step();
            if (!danger.GameLost || danger.GameWon) throw new Exception("Hazard");
        }
        VerifyHealthPreview(directory, player, zone);
        VerifyCheckpointPreview(directory, player, zone);
        using (var sim = new EngineRuntimeService(directory, [player, zone]))
        {
            sim.ConfigureMovement(player, 10000, "WASD");
            sim.SetPaused(true);
            sim.SetPreviewFocus(true);
            sim.SetMovementKey(3, true);
            sim.Step();
            var events = sim.DrainTriggerEvents();
            if (events.Dropped != 0 || !events.Events.SequenceEqual(new PreviewTriggerEvent[] { new(zone.Id, true), new(zone.Id, false) }) ||
                sim.CaptureSnapshot().Single(e => e.Id == player.Id).Transform.PositionX < 160)
                throw new Exception("Swept nonblocking trigger");
            sim.Step();
            if (sim.DrainTriggerEvents().Events.Length != 0) throw new Exception("Duplicate trigger exit");
        }
        var initial = ForgeSceneTransform2D.Write(zone, ForgeTransform2D.Default);
        using (var sim = new EngineRuntimeService(directory, [player, initial]))
        {
            sim.ConfigureMovement(player, 60, "WASD");
            sim.SetPaused(true);
            sim.Step();
            if (!sim.DrainTriggerEvents().Events.SequenceEqual(new PreviewTriggerEvent[] { new(zone.Id, true) }))
                throw new Exception("Stationary initial overlap");
            sim.Step();
            if (sim.DrainTriggerEvents().Events.Length != 0) throw new Exception("Repeated initial enter");
            sim.SetPreviewFocus(true);
            sim.SetMovementKey(3, true);
            for (int j = 0; j < 5; j++) sim.Step();
            if (!sim.DrainTriggerEvents().Events.SequenceEqual(new PreviewTriggerEvent[] { new(zone.Id, false) }))
                throw new Exception("Trigger exit after overlap");
        }
        var wall = SceneBox2D.Write(ForgeSceneTransform2D.Write(obstacle with { Id = Guid.NewGuid() },
            ForgeTransform2D.Default with { PositionX = 20 }), new SceneBox2D(1, 100));
        using (var sim = new EngineRuntimeService(directory, [player, zone, wall]))
        {
            sim.ConfigureMovement(player, 10000, "WASD");
            sim.SetPaused(true);
            sim.SetPreviewFocus(true);
            sim.SetMovementKey(3, true);
            sim.Step();
            if (sim.DrainTriggerEvents().Events.Length != 0 ||
                Math.Abs(sim.CaptureSnapshot().Single(e => e.Id == player.Id).Transform.PositionX - 17.5) > 1e-6)
                throw new Exception("Trigger behind blocking wall");
        }
        using (var sim = new EngineRuntimeService(directory, [player, SceneBox2D.Write(zone, zoneShape with { CollidesWith = 0 })]))
        {
            sim.ConfigureMovement(player, 10000, "WASD");
            sim.SetPaused(true);
            sim.SetPreviewFocus(true);
            sim.SetMovementKey(3, true);
            sim.Step();
            if (sim.DrainTriggerEvents().Events.Length != 0) throw new Exception("Filtered trigger");
        }
    }

    /// <summary>Check Cyrillic glyph coverage and both languages in the actual F5 window at minimum width.</summary>
    private static async Task VerifyPreviewTextAsync(RuntimePreviewWindow window)
    {
        double oldWidth = window.Width;
        var language = EditorLocalization.Get("PreviewStop") == "Stop" ? "en" : "ru";
        try
        {
            window.Width = window.MinWidth;
            EditorLocalization.Apply("en");
            window.ApplyLanguage();
            if (window.Title != "Project Forge — Runtime Preview") throw new Exception("English preview title");
            EditorLocalization.Apply("ru");
            window.ApplyLanguage();
            await Task.Delay(150);
            var header = window.GetVisualDescendants().OfType<TextBlock>()
                .Single(t => t.Text == "Предпросмотр игры · 2D");
            // Compare rendered glyphs so identical missing-character boxes cannot pass.
            string RenderLetter(char letter)
            {
                var sample = new TextBlock
                {
                    FontFamily = header.FontFamily, FontWeight = header.FontWeight, FontSize = 26,
                    Foreground = Avalonia.Media.Brushes.White, Text = letter.ToString()
                };
                sample.Measure(new Size(48, 48));
                sample.Arrange(new Rect(0, 0, 48, 48));
                using var raster = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(48, 48));
                raster.Render(sample);
                using var buffer = new MemoryStream();
                raster.Save(buffer, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                return Convert.ToBase64String(buffer.ToArray());
            }
            const string letters = " АЯаяЁёЖй";
            if (letters.Select(RenderLetter).Distinct().Count() != letters.Length)
                throw new Exception("Missing Cyrillic glyphs");
            if (window.Title != "Project Forge — Предпросмотр игры" || header.Bounds.Width <= 0 ||
                !window.GetVisualDescendants().OfType<Button>().Any(b => b.Content?.ToString() == "Продолжить  F7"))
                throw new Exception("Russian preview controls");
            if (Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS") == "1")
            {
                Directory.CreateDirectory("out/editor-views");
                using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
                image.Render(window);
                image.Save("out/editor-views/preview-ru.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Width = oldWidth;
            EditorLocalization.Apply(language);
            window.ApplyLanguage();
        }
    }

    /// <summary>Reproduce the F5 labels on enabled, sprite-free scene objects, including a rotated marker.</summary>
    private static async Task VerifySceneLabelsAsync(string directory, SceneCamera camera)
    {
        string[] names = ["Игрок", "Объект", "Object", "Object 1"];
        var entities = names.Select((name, i) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = i != 3 },
            new ForgeTransform2D((i - 1) * 140, 0, i == 2 ? -90 : 0, i == 2 ? 0.6 : 1, 1))).ToArray();
        using var session = new EngineRuntimeService(directory, entities);
        var window = new RuntimePreviewWindow(directory, session, camera);
        try
        {
            window.Show();
            await Task.Delay(150);
            session.SetPaused(true);
            session.Step();
            var snapshot = session.CaptureSnapshot();
            if (snapshot.Count != 3 || snapshot.Any(item => item.Name != entities.Single(e => e.Id == item.Id).Name))
                throw new Exception("Runtime scene names");
            window.Render(snapshot);
            await Task.Delay(100);
            var labels = window.GetVisualDescendants().OfType<Viewbox>()
                .Where(box => box.Parent is Border { Parent: Canvas })
                .Select(box => (box.Child as TextBlock)?.Text).ToArray();
            if (labels.Length != 3 || names.Take(3).Any(name => !labels.Contains(name)))
                throw new Exception("Wrong F5 labels: " + string.Join(", ", labels));
            if (Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS") == "1")
            {
                Directory.CreateDirectory("out/editor-views");
                using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height));
                image.Render(window);
                image.Save("out/editor-views/scene-labels.png", new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
        }
        finally { window.Close(); }
    }

    /// <summary>Builds a small valid graph with a start message and, optionally, one trigger entry message.</summary>
    private static GraphDocument MessageGraph(string message, Guid? trigger = null)
    {
        GraphNode Node(string type, Dictionary<string, JsonElement> properties) => new()
        {
            Id = Guid.NewGuid(), NodeTypeId = type, NodeVersion = 1, Position = new() { X = 0, Y = 0 },
            Properties = properties, Ports = GraphNodeTypes.Ports(type)
        };
        GraphConnection Connect(GraphNode from, GraphNode to) => new()
        { Id = Guid.NewGuid(), FromNodeId = from.Id, FromPortId = "out", ToNodeId = to.Id, ToPortId = "in" };
        GraphEvent Entry(GraphNode node) => new()
        { Id = Guid.NewGuid(), EventTypeId = node.NodeTypeId, Name = node.NodeTypeId, EntryNodeId = node.Id, PayloadParameters = [] };
        var start = Node(GraphNodeTypes.Start, new());
        var text = Node(GraphNodeTypes.Message, new() { ["text"] = JsonSerializer.SerializeToElement(message) });
        var end = Node(GraphNodeTypes.End, new());
        var nodes = new List<GraphNode> { start, text, end };
        var connections = new List<GraphConnection> { Connect(start, text), Connect(text, end) };
        var events = new List<GraphEvent> { Entry(start) };
        if (trigger is Guid id)
        {
            var entry = Node(GraphNodeTypes.TriggerEnter, new() { ["entity_id"] = JsonSerializer.SerializeToElement(id) });
            nodes.Add(entry);
            connections.Add(Connect(entry, text));
            events.Add(Entry(entry));
        }
        return new()
        {
            Format = "forge-graph", SchemaVersion = 1, GraphId = Guid.NewGuid(), Name = message,
            Variables = [], Functions = [], ExposedParameters = [], Events = events.ToArray(),
            Nodes = nodes.ToArray(), Connections = connections.ToArray()
        };
    }

    /// <summary>Exercise export isolation and the complete playable loop using the actual game window.</summary>
    private static async Task VerifyGameExportAsync(string parent, ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        var root = Path.Combine(parent, "Тест экспорта");
        Directory.CreateDirectory(Path.Combine(root, "Engine"));
        Directory.CreateDirectory(Path.Combine(root, "Editor"));
        foreach (var file in new[] { "Project Forge.exe", "Engine/forge_abi.dll", "Editor/ProjectForge.Editor.exe", "Editor/unrelated.txt" })
            File.WriteAllText(Path.Combine(root, file), "fixture");
        File.WriteAllText(Path.Combine(root, "Engine/runtime-files.txt"), "ProjectForge.Editor.exe");
        Directory.CreateDirectory(Path.Combine(root, "Game"));
        File.WriteAllText(Path.Combine(root, "box2d.txt"), "fixture");
        // An unsaved authored HUD must travel in the exact exported scene snapshot.
        const string authoredText = "Победите в испытании";
        var authored = new HudDocument { Version = 1, Texts = [new HudText
        {
            Id = Guid.NewGuid(), Text = authoredText, Anchor = HudAnchor.TopRight, OffsetX = 16, OffsetY = 16,
            Width = 280, Height = 70, FontSize = 20, Color = "#FFFFFF"
        }, new HudText
        {
            Id = Guid.NewGuid(), Text = "Собрано: ", Anchor = HudAnchor.TopLeft, OffsetX = 12, OffsetY = 12,
            Width = 160, Height = 42, FontSize = 20, Color = "#FFFFFF", Binding = new HudBinding { Source = HudValueSource.Collected }
        }] };
        var collectedMeter = new HudMeter { Id = Guid.NewGuid(), Text = "Цель: ", Anchor = HudAnchor.BottomRight,
            OffsetX = 12, OffsetY = 12, Width = 180, Height = 32, FontSize = 16, Color = "#FFFFFF",
            Fill = "#397E6D", Background = "#263142", Minimum = 0, Maximum = 2,
            Binding = new HudBinding { Source = HudValueSource.Collected } };
        scene = SceneHud.Write(scene, authored with { Meters = [collectedMeter] });
        var exe = await ProjectService.ExportGameAsync(root, root, project, scene);
        var bundle = Path.GetDirectoryName(exe)!;
        if (!File.Exists(exe) || Path.GetFileName(bundle) != "Game-2" || File.Exists(Path.Combine(bundle, "Editor/unrelated.txt")))
            throw new Exception("Export isolation");
        var game = RuntimePreviewWindow.OpenGame(Path.Combine(bundle, "Data", "Project.forgeproj"));
        try
        {
            game.Show();
            await Task.Delay(150);
            if (game.GetVisualDescendants().OfType<Button>().Any(b => b.IsVisible && b.Content?.ToString() == EditorLocalization.Get("GraphDebugShow")))
                throw new Exception("Debugger visible in exported game");
            game.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F9 });
            if (game.CameraInspection != null) throw new Exception("Editor camera inspection leaked into game");
            bool Displays(string message) => game.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == message);
            if (!Displays(authoredText) || !Displays("Собрано: 0")) throw new Exception("Authored HUD absent from exported game");
            game.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
            if (!Displays(EditorLocalization.Get("ButtonPause") + " · Esc")) throw new Exception("Game pause");
            game.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
            game.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.D });
            for (int i = 0; i < 80 && !Displays(EditorLocalization.Get("GameWon")); i++) await Task.Delay(100);
            if (!Displays(EditorLocalization.Get("GameWon"))) throw new Exception("Collect did not finish");
            var meter = game.GetVisualDescendants().OfType<ProgressBar>().Single(bar => bar.IsVisible && bar.Tag is not Guid);
            var customMeter = game.GetVisualDescendants().OfType<ProgressBar>().Single(bar => bar.Tag is Guid id && id == collectedMeter.Id);
            if (meter.Value != 2 || meter.Maximum != 2 || customMeter.Value != 1 || !Displays("Собрано: 2")) throw new Exception("Collect HUD progress");
            game.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get("GameRetry"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!Displays(EditorLocalization.Format("GameCount", 0, 2)) || meter.Value != 0 || !Displays("Собрано: 0") ||
                game.GetVisualDescendants().OfType<ProgressBar>().Single(bar => bar.Tag is Guid id && id == collectedMeter.Id).Value != 0)
                throw new Exception("Game reset");
        }
        finally { game.Close(); }

        // Export another project with an unsaved secondary scene selected as the entry point.
        var service = new ProjectService();
        var multi = await service.CreateAsync(root, "Multi Scene");
        var main = await service.LoadMainSceneAsync(multi);
        var other = await service.CreateSceneAsync(multi, "Уровень 2");
        var spriteRoot = Path.Combine(Path.GetDirectoryName(multi.ProjectFilePath)!, "Assets", "Sprites");
        // Valid tiny PNG reused by one scene, plus an asset referenced only by the other scene.
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFUlEQVR4nGP8////fwYGBgYmBigAAD34BADaOyqcAAAAAElFTkSuQmCC");
        File.WriteAllBytes(Path.Combine(spriteRoot, "shared.png"), png);
        File.WriteAllBytes(Path.Combine(spriteRoot, "main-only.png"), png);
        File.WriteAllBytes(Path.Combine(spriteRoot, "hud-only.png"), png);
        var hudPicture = new HudImage { Id = Guid.NewGuid(), Text = "Знак", AssetPath = "Assets/Sprites/hud-only.png",
            Anchor = HudAnchor.BottomLeft, OffsetX = 12, OffsetY = 12, Width = 52, Height = 52, FontSize = 14, Color = "#FFFFFF" };
        main = main with { Entities = [
            ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Shared" }, "Assets/Sprites/shared.png"),
            ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Main only" }, "Assets/Sprites/main-only.png")
        ] };
        await service.SaveMainSceneAsync(multi, main);
        var draft = other with { Entities = [ForgeSceneSprite2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Unsaved" }, "Assets/Sprites/shared.png")] };
        draft = SceneHud.Write(draft, new HudDocument { Version = 1, Texts = [], Images = [hudPicture] });
        var multiExe = await ProjectService.ExportGameAsync(root, root, multi, draft);
        var exported = await service.OpenAsync(Path.Combine(Path.GetDirectoryName(multiExe)!, "Data", "Project.forgeproj"));
        var exportedScenes = await service.LoadSceneCatalogAsync(exported);
        if (exported.DefaultScene != other.SceneId || exportedScenes.Length != 2 ||
            exportedScenes.Single(s => s.SceneId == other.SceneId).Entities.Single().Name != "Unsaved" ||
            exportedScenes.Single(s => s.SceneId == main.SceneId).Entities.Length != 2 ||
            Directory.GetFiles(Path.Combine(Path.GetDirectoryName(exported.ProjectFilePath)!, "Assets", "Sprites")).Length != 3 ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(exported.ProjectFilePath)!, "Assets", "Sprites", "hud-only.png")) ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(exported.ProjectFilePath)!, "Assets", "Sprites", "main-only.png")) ||
            (await service.LoadSceneAsync(multi, "Уровень 2.forgeScene")).Entities.Length != 0 ||
            (await service.OpenAsync(multi.ProjectFilePath)).DefaultScene != main.SceneId)
            throw new Exception("Multi-scene export snapshot");
        // A two-scene game uses stable UUID portals (not renamed export filenames).
        ForgeSceneEntity Actor(string name) =>
            SceneBox2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name }, new SceneBox2D(4, 4));
        ForgeSceneEntity Portal(Guid target, double x) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Portal" },
                new ForgeTransform2D(x, 0, 0, 1, 1)),
                new SceneBox2D(12, 30, IsTrigger: true, TriggerAction: 7, TargetScene: target));
        var firstActor = Actor("First");
        var secondActor = Actor("Second");
        // The outward transition is graph-controlled, with a plain trigger and no portal preset.
        var plainTrigger = Portal(other.SceneId, 50);
        plainTrigger = SceneBox2D.Write(plainTrigger, SceneBox2D.Read(plainTrigger)!.Value with { TriggerAction = 0, TargetScene = null });
        main = new ScenePlayer(firstActor.Id, 600).Write(main with { Entities = [firstActor, plainTrigger] });
        other = new ScenePlayer(secondActor.Id, 600).Write(other with { Entities = [secondActor, Portal(main.SceneId, 0)] });
        HudDocument LevelHud(string text) => authored with
        { Texts = [authored.Texts[0] with { Id = Guid.NewGuid(), Text = text }] };
        main = SceneHud.Write(main, LevelHud("HUD первого уровня"));
        var nextButton = new HudButton { Id = Guid.NewGuid(), Text = "Задание", Anchor = HudAnchor.TopLeft,
            OffsetX = 12, OffsetY = 12, Width = 140, Height = 50, FontSize = 20, Color = "#FFFFFF", Background = "#405A78" };
        var secondaryHud = LevelHud("HUD второго уровня");
        other = SceneHud.Write(other, secondaryHud with { Buttons = [nextButton], Images = [hudPicture],
            Texts = [secondaryHud.Texts[0], secondaryHud.Texts[0] with { Id = Guid.NewGuid(), Text = "Общий счёт: ", OffsetY = 100,
                Binding = new HudBinding { Source = HudValueSource.SessionInt, SessionKey = "ОбщийСчёт" } }] });
        await service.SaveMainSceneAsync(multi, main);
        await service.SaveSceneAsync(multi, other);
        var travelDraft = new SceneGraphDraft(MessageGraph("Граф первого уровня", main.Entities[1].Id),
            ProjectService.GraphTriggers(main), [other.SceneId]);
        var travel = travelDraft.AddNode(GraphNodeTypes.ChangeScene, 280, 220);
        travelDraft.SetProperties(travel, "", other.SceneId, 0);
        var travelEntry = travelDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.TriggerEnter).Id;
        var travelMessage = travelDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        travelDraft.Connect(travelEntry, "out", travel);
        travelDraft.Connect(travel, "out", travelMessage);
        var sharedScore = travelDraft.AddVariable("SharedScore", 17);
        var storeScore = travelDraft.AddNode(GraphNodeTypes.StoreSessionInt, 200, 80);
        travelDraft.SetProperties(storeScore, "ОбщийСчёт", sharedScore, 0);
        travelDraft.Connect(travelDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id, "out", storeScore);
        // A silent PCM fixture verifies referenced-only game export through the real scene graph.
        const string audioAsset = "Assets/Audio/clip-export.wav";
        string audioFolder = ProjectAudioAssets.AudioDirectory(Path.GetDirectoryName(multi.ProjectFilePath)!, true)!;
        byte[] wave = new byte[48];
        "RIFF"u8.CopyTo(wave);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4), 40);
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(16), 16);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(22), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(24), 8000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(28), 16000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(32), 2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(34), 16);
        "data"u8.CopyTo(wave.AsSpan(36));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(40), 4);
        File.WriteAllBytes(Path.Combine(audioFolder, "clip-export.wav"), wave);
        File.WriteAllBytes(Path.Combine(audioFolder, "clip-unused.wav"), wave);
        var playAudio = travelDraft.AddNode(GraphNodeTypes.PlayAudio, 480, 80);
        travelDraft.SetProperties(playAudio, audioAsset, null, 0, loopAudio: true);
        var gainAudio = travelDraft.AddNode(GraphNodeTypes.SetAudioVolume, 700, 80);
        travelDraft.SetProperties(gainAudio, audioAsset, null, 0);
        travelDraft.Connect(storeScore, "out", playAudio);
        travelDraft.Connect(playAudio, "out", gainAudio);
        travelDraft.Connect(gainAudio, "out", travelMessage);
        var firstGraph = await ProjectService.SaveSceneGraphAsync(multi, main, travelDraft.Document, null);
        var audioCommands = firstGraph.Compiled.Instantiate().Start().Commands;
        if (audioCommands.Length != 2 || !audioCommands[0].LoopAudio ||
            audioCommands[1].Kind != GraphGameCommandKind.SetAudioVolume)
            throw new Exception("Saved scene audio loop/volume controls");
        var secondDraft = new SceneGraphDraft(MessageGraph("Граф второго уровня"), [], sceneButtons: new HashSet<Guid> { nextButton.Id });
        var nextClick = secondDraft.AddNode(GraphNodeTypes.UiClick, 40, 240);
        var incomingScore = secondDraft.AddVariable("IncomingScore", 0);
        var loadScore = secondDraft.AddNode(GraphNodeTypes.LoadSessionInt, 300, 240);
        secondDraft.SetProperties(loadScore, "ОбщийСчёт", incomingScore, 0);
        var nextMessage = secondDraft.AddNode(GraphNodeTypes.MessageInt, 560, 240);
        secondDraft.SetProperties(nextMessage, "Задание получено: ", incomingScore, 0);
        secondDraft.Connect(nextClick, "out", loadScore);
        secondDraft.Connect(loadScore, "out", nextMessage);
        secondDraft.Connect(nextMessage, "out", secondDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id);
        var secondGraph = await ProjectService.SaveSceneGraphAsync(multi, other, secondDraft.Document, null);
        // The audit reads source (not compiled graphs) so deleted and malformed WAVs remain diagnosable.
        string graphFile = Path.Combine(Path.GetDirectoryName(multi.ProjectFilePath)!, ProjectService.SceneGraphRelative(other.SceneId));
        string invalidAudio = Path.Combine(audioFolder, "broken.wav");
        File.WriteAllBytes(invalidAudio, [1, 2, 3]);
        var audioAuditDraft = secondGraph.Document with
        {
            Nodes = secondGraph.Document.Nodes.Append(new GraphNode
            {
                Id = Guid.NewGuid(), NodeTypeId = GraphNodeTypes.StopAudio, NodeVersion = 1,
                Position = new GraphPosition { X = 0, Y = 0 },
                Properties = new() { ["asset_path"] = JsonSerializer.SerializeToElement("Assets/Audio/missing.wav") }
            }).ToArray()
        };
        byte[] rawGraph = GraphJson.Serialize(audioAuditDraft);
        try
        {
            File.WriteAllBytes(graphFile, rawGraph);
            var audioRows = await service.InspectAudioAssetsAsync(multi);
            AssetAuditEntry AudioRow(string name) => audioRows.Single(row => row.AssetPath == "Assets/Audio/" + name);
            if (AudioRow("clip-export.wav").Status != AssetAuditStatus.Used ||
                AudioRow("clip-export.wav").References.Length != 2 ||
                AudioRow("clip-unused.wav").Status != AssetAuditStatus.NoKnownReferences ||
                AudioRow("missing.wav").Status != AssetAuditStatus.MissingOrUnsafe ||
                !AudioRow("missing.wav").References.Single().Contains(GraphNodeTypes.StopAudio) ||
                AudioRow("broken.wav").Status != AssetAuditStatus.MissingOrUnsafe ||
                !rawGraph.SequenceEqual(File.ReadAllBytes(graphFile)) ||
                !firstGraph.Bytes.SequenceEqual(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(multi.ProjectFilePath)!, ProjectService.SceneGraphRelative(main.SceneId)))) ||
                !wave.SequenceEqual(File.ReadAllBytes(Path.Combine(audioFolder, "clip-unused.wav"))))
                throw new Exception("Audio audit classification, graph reference or mutation");
            var audioDialog = new AssetAuditWindow(audioRows, audio: true);
            audioDialog.Show();
            await Task.Delay(100);
            audioDialog.Close();
        }
        finally
        {
            File.WriteAllBytes(graphFile, secondGraph.Bytes);
            File.Delete(invalidAudio);
        }

        try
        {
            _ = await ProjectService.SaveSceneGraphAsync(multi, main, MessageGraph("Нельзя перезаписать"), null);
            throw new Exception("Stale graph overwrite accepted");
        }
        catch (IOException) { }
        try
        {
            _ = await ProjectService.SaveSceneGraphAsync(multi, main, MessageGraph("Ошибочная цель", Guid.NewGuid()), firstGraph.Digest);
            throw new Exception("Missing graph trigger accepted");
        }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }
        foreach (var invalidTarget in new[] { main.SceneId, Guid.NewGuid() })
        {
            var invalidGraph = firstGraph.Document with
            {
                Nodes = firstGraph.Document.Nodes.Select(n => n.Id == travel
                    ? n with { Properties = new() { ["scene_id"] = JsonSerializer.SerializeToElement(invalidTarget) } } : n).ToArray()
            };
            try
            {
                _ = await ProjectService.SaveSceneGraphAsync(multi, main, invalidGraph, firstGraph.Digest);
                throw new Exception("Invalid graph scene target accepted");
            }
            catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }
        }
        var missingImage = SceneHud.Write(main, LevelHud("Missing image") with
            { Images = [hudPicture with { AssetPath = "Assets/Sprites/not-present.png" }] });
        try { _ = await ProjectService.ExportGameAsync(root, root, multi, missingImage); throw new Exception("Missing HUD asset exported"); }
        catch (InvalidDataException) { }
        var portalExe = await ProjectService.ExportGameAsync(root, root, multi, main);
        var graphExport = Path.Combine(Path.GetDirectoryName(portalExe)!, "Data");
        if (!File.ReadAllBytes(Path.Combine(graphExport, audioAsset)).SequenceEqual(wave) ||
            File.Exists(Path.Combine(graphExport, "Assets/Audio/clip-unused.wav")))
            throw new Exception("Exported audio references");
        if (!File.ReadAllBytes(Path.Combine(graphExport, ProjectService.SceneGraphRelative(main.SceneId))).SequenceEqual(firstGraph.Bytes) ||
            !File.ReadAllBytes(Path.Combine(graphExport, ProjectService.SceneGraphRelative(other.SceneId))).SequenceEqual(secondGraph.Bytes))
            throw new Exception("Exported graph snapshots");
        var portalGame = RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(portalExe)!, "Data", "Project.forgeproj"));
        try
        {
            portalGame.Show();
            await Task.Delay(150);
            bool DisplaysLogic(string text) => portalGame.GetVisualDescendants().OfType<TextBlock>().Any(block => block.IsVisible && block.Text == text);
            if (!DisplaysLogic("Граф первого уровня") || !DisplaysLogic("HUD первого уровня")) throw new Exception("Standalone graph/HUD start");
            portalGame.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.D });
            for (int i = 0; i < 50 && !portalGame.Title!.EndsWith(other.Name); i++) await Task.Delay(80);
            await Task.Delay(100);
            if (!portalGame.Title!.EndsWith(other.Name) || !DisplaysLogic("Граф второго уровня") ||
                !DisplaysLogic("HUD второго уровня") || !DisplaysLogic("Общий счёт: 17") || DisplaysLogic("HUD первого уровня"))
                throw new Exception("Portal did not open second level with its graph and HUD");
            if (!portalGame.GetVisualDescendants().OfType<Image>().Any(image => image.Tag is Guid id && id == hudPicture.Id && image.Source is not null))
                throw new Exception("HUD-only image omitted from Game.exe");
            var taskButton = portalGame.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid id && id == nextButton.Id);
            portalGame.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
            taskButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            portalGame.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
            await Task.Delay(150);
            if (DisplaysLogic("Задание получено: 17")) throw new Exception("Paused Game.exe accepted HUD button");
            taskButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 10 && !DisplaysLogic("Задание получено: 17"); i++) await Task.Delay(50);
            if (!DisplaysLogic("Задание получено: 17")) throw new Exception("Exported game HUD button failed");
            // Player spawns inside the return portal; it must not immediately transition again.
            await Task.Delay(250);
            if (!portalGame.Title!.EndsWith(other.Name)) throw new Exception("Portal spawn bounced");
            portalGame.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.D });
            await Task.Delay(220);
            portalGame.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, PhysicalKey = PhysicalKey.D });
            portalGame.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.A });
            for (int i = 0; i < 50 && !portalGame.Title!.EndsWith(main.Name); i++) await Task.Delay(80);
            await Task.Delay(100);
            if (!portalGame.Title!.EndsWith(main.Name) || !DisplaysLogic("Граф первого уровня") ||
                !DisplaysLogic("HUD первого уровня") || DisplaysLogic("HUD второго уровня"))
                throw new Exception("Portal return did not open first level with its graph and HUD");
        }
        finally { portalGame.Close(); }
        var invalid = main with { Entities = [firstActor, Portal(Guid.NewGuid(), 50)] };
        try
        {
            _ = await ProjectService.ExportGameAsync(root, root, multi, invalid);
            throw new Exception("Missing portal target exported");
        }
        catch (InvalidDataException) { }
        // A graph-bound scene copy has an independent graph identity and remapped trigger references.
        var graphCopyScene = await service.DuplicateSceneAsync(multi, "Main.forgeScene", "Копия графа");
        var graphCopy = await ProjectService.LoadSceneGraphAsync(multi, graphCopyScene);
        if (graphCopy is null || graphCopy.Document.GraphId == firstGraph.Document.GraphId ||
            graphCopy.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.TriggerEnter).Properties["entity_id"].GetGuid() != graphCopyScene.Entities[1].Id ||
            graphCopy.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.ChangeScene).Properties["scene_id"].GetGuid() != other.SceneId ||
            !File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(multi.ProjectFilePath)!, ProjectService.SceneGraphRelative(main.SceneId))).SequenceEqual(firstGraph.Bytes))
            throw new Exception("Duplicate graph scene remapping");
        // A copied level keeps the scene settings and portal target, with newly mapped identities.
        var copyProfile = new CameraProfile(-15, 20, 32, 24, 0.125, true, -800, -500, 800, 500);
        other = new SceneCamera(secondActor.Id, 1.5, copyProfile).Write(other with
        {
            Entities = [secondActor, other.Entities[1] with { ParentId = secondActor.Id, Enabled = false }]
        });
        other = SceneMovementKeys.Write(other, "IJKL");
        await service.SaveSceneAsync(multi, other);
        var originalBytes = File.ReadAllBytes(other.SceneFilePath);
        var copy = await service.DuplicateSceneAsync(multi, Path.GetFileName(other.SceneFilePath), "Копия уровня");
        copy = await service.LoadSceneAsync(multi, Path.GetFileName(copy.SceneFilePath));
        if (copy.Name != "Копия уровня" || copy.SceneId == other.SceneId ||
            copy.Entities.Length != 2 || copy.Entities.Any(entity => other.Entities.Any(old => old.Id == entity.Id)) ||
            copy.Entities[1].ParentId != copy.Entities[0].Id || copy.Entities[1].Enabled ||
            ScenePlayer.Read(copy) != new ScenePlayer(copy.Entities[0].Id, 600) ||
            SceneCamera.Read(copy) != new SceneCamera(copy.Entities[0].Id, 1.5, copyProfile) ||
            SceneMovementKeys.Read(copy) != "IJKL" ||
            SceneBox2D.Read(copy.Entities[1])?.TargetScene != main.SceneId ||
            !originalBytes.SequenceEqual(File.ReadAllBytes(other.SceneFilePath)))
            throw new Exception("Duplicate scene did not preserve content or remap identities");
        try
        {
            _ = await service.DuplicateSceneAsync(multi, Path.GetFileName(other.SceneFilePath), "КОПИЯ УРОВНЯ");
            throw new Exception("Duplicate scene overwrote existing file");
        }
        catch (IOException) { }
        ProjectService.ValidateSceneTransitions(await service.LoadSceneCatalogAsync(multi));
        // Duplicate non-default scene UUIDs must be rejected before publishing anything.
        File.Copy(other.SceneFilePath, Path.Combine(Path.GetDirectoryName(other.SceneFilePath)!, "Duplicate.forgeScene"));
        try
        {
            _ = await ProjectService.ExportGameAsync(root, root, multi, draft);
            throw new Exception("Duplicate scene UUID exported");
        }
        catch (InvalidDataException) { }
    }

    /// <summary>Completes the bundled Adventure example using its authored scene files and fixed-step runtime.</summary>
    private static async Task VerifyAdventureAsync()
    {
        var service = new ProjectService();
        var directory = Path.GetFullPath("samples/Adventure");
        var project = await service.OpenAsync(Path.Combine(directory, "Project.forgeproj"));
        var levels = await service.LoadSceneCatalogAsync(project);
        ProjectService.ValidateSceneTransitions(levels);
        if (levels.Length != 2 || levels.Any(level => SceneHud.Read(level).Texts.Length != 3 || SceneHud.Read(level).Buttons.Length != 1 || SceneHud.Read(level).Meters.Length != 1 || SceneHud.Read(level).Images.Length != 1)) throw new Exception("Adventure scene count / HUD");
        var events = DescribeSceneEvents(levels.Single(level => level.SceneId == project.DefaultScene), levels);
        if (events.Length != 5 || !events.Any(row => row.Label.Contains(levels.Single(level => level.SceneId != project.DefaultScene).Name)) ||
            !events.Any(row => row.Label.Contains("25")))
            throw new Exception("Adventure event overview");
        var graphs = await ProjectService.LoadSceneGraphsAsync(project, levels);
        if (graphs.Count != 2) throw new Exception("Adventure graph catalog");
        var start = levels.Single(level => level.SceneId == project.DefaultScene);
        EngineRuntimeService Start(ForgeSceneManifest level, PreviewCheckpoint? checkpoint = null, GraphSessionState? sessionState = null)
        {
            var player = ScenePlayer.Read(level);
            var session = EngineRuntimeService.StartScene(directory, level.Entities,
                level.Entities.Single(entity => entity.Id == player.Id), player.Speed,
                SceneMovementKeys.Read(level), checkpoint, graphs.GetValueOrDefault(level.SceneId)?.Compiled, hud: SceneHud.Read(level), session: sessionState);
            session.SetPaused(true);
            session.SetPreviewFocus(true);
            return session;
        }
        Guid destination;
        GraphSessionState carried;
        using (var lab = Start(start))
        {
            if (lab.LogicStatus != "Экспедиция: двигайтесь вправо к порталу.") throw new Exception("Adventure start graph");
            if (!lab.QueueHudClick(SceneHud.Read(start).Buttons.Single().Id)) throw new Exception("Adventure help button not bound");
            lab.Step();
            if (lab.InspectLogic()?.EventType != "GraphUiClick" || lab.LogicStatus != "Экспедиция: двигайтесь вправо к порталу.")
                throw new Exception("Adventure help click");
            lab.SetMovementKey(3, true);
            for (int tick = 0; tick < 240 && !lab.GameEnded && lab.PendingScene is null; tick++) lab.Step();
            if (lab.PendingScene is not Guid target || lab.GameEnded || lab.PlayerHealth != 85 ||
                !lab.GameStatus().Contains(EditorLocalization.Get("GameCheckpoint")) || lab.LogicStatus != "Переход между уровнями.")
                throw new Exception("Adventure laboratory could not reach portal");
            destination = target;
            carried = lab.SessionState;
            if (carried.Read("Экспедиция.Этап") != 2) throw new Exception("Adventure session not stored");
        }
        using (var storage = Start(levels.Single(level => level.SceneId == destination), sessionState: carried))
        {
            if (storage.InspectLogic()?.Variables.Single(v => v.Name == "Этап").Value != 2)
                throw new Exception("Adventure did not load shared stage");
            storage.SetMovementKey(3, true);
            for (int tick = 0; tick < 240 && !storage.GameEnded; tick++) storage.Step();
            if (!storage.GameWon || storage.GameLost || storage.LogicStatus != "Маяк достигнут.")
                throw new Exception("Adventure storage could not finish with its graph");
        }
        PreviewCheckpoint? saved;
        using (var hazard = Start(start))
        {
            hazard.SetMovementKey(3, true);
            for (int tick = 0; tick < 120; tick++) hazard.Step();
            hazard.SetMovementKey(3, false);
            hazard.SetMovementKey(2, true);
            for (int tick = 0; tick < 40 && !hazard.GameEnded; tick++) hazard.Step();
            saved = hazard.RetryCheckpoint;
            if (!hazard.GameLost || saved == null || saved.SharedState?.Read("Экспедиция.Этап") != 1 ||
                hazard.SessionState.Read("Экспедиция.Этап") != 3) throw new Exception("Adventure hazard / checkpoint session snapshot");
        }
        // A graph can control gameplay, including its initial health before trigger observation.
        var actionDraft = SceneGraphDraft.Create("Gameplay", ProjectService.GraphTriggers(start));
        var startNode = actionDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var messageNode = actionDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var endNode = actionDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var startHealth = actionDraft.AddNode(GraphNodeTypes.ChangeHealth, 200, 200);
        actionDraft.SetProperties(startHealth, "", null, -30);
        actionDraft.Connect(startNode, "out", startHealth);
        var initialHealth = actionDraft.AddVariable("InitialHealth", 0);
        var readInitial = actionDraft.AddNode(GraphNodeTypes.ReadGameInt, 400, 200);
        actionDraft.SetProperties(readInitial, "health", initialHealth, 0);
        actionDraft.Connect(startHealth, "out", readInitial);
        actionDraft.Connect(readInitial, "out", messageNode);
        var portalId = start.Entities.Single(e => SceneBox2D.Read(e) is { TriggerAction: 7 }).Id;
        var portalEvent = actionDraft.AddNode(GraphNodeTypes.TriggerEnter, 0, 400);
        actionDraft.SetProperties(portalEvent, "", portalId, 0);
        var healNode = actionDraft.AddNode(GraphNodeTypes.ChangeHealth, 200, 400);
        actionDraft.SetProperties(healNode, "", null, 20);
        var winNode = actionDraft.AddNode(GraphNodeTypes.Win, 400, 400);
        actionDraft.Connect(portalEvent, "out", healNode);
        var portalHealth = actionDraft.AddVariable("PortalHealth", 0);
        var portalCollected = actionDraft.AddVariable("PortalCollected", 0);
        var portalGoal = actionDraft.AddVariable("PortalGoal", 0);
        var readHealth = actionDraft.AddNode(GraphNodeTypes.ReadGameInt, 400, 400);
        actionDraft.SetProperties(readHealth, "health", portalHealth, 0);
        var readCollected = actionDraft.AddNode(GraphNodeTypes.ReadGameInt, 600, 400);
        actionDraft.SetProperties(readCollected, "collected", portalCollected, 0);
        var readGoal = actionDraft.AddNode(GraphNodeTypes.ReadGameInt, 800, 400);
        actionDraft.SetProperties(readGoal, "goal", portalGoal, 0);
        actionDraft.Connect(healNode, "out", readHealth);
        actionDraft.Connect(readHealth, "out", readCollected);
        actionDraft.Connect(readCollected, "out", readGoal);
        actionDraft.Connect(readGoal, "out", winNode);
        actionDraft.Connect(winNode, "out", endNode);
        var damageId = start.Entities.Single(e => SceneBox2D.Read(e) is { TriggerAction: 4 }).Id;
        var exitNode = actionDraft.AddNode(GraphNodeTypes.TriggerExit, 0, 600);
        actionDraft.SetProperties(exitNode, "", damageId, 0);
        var exitMessage = actionDraft.AddNode(GraphNodeTypes.Message, 200, 600);
        actionDraft.SetProperties(exitMessage, "Выход из зоны", null, 0);
        actionDraft.Connect(exitNode, "out", exitMessage);
        actionDraft.Connect(exitMessage, "out", endNode);
        var playerSettings = ScenePlayer.Read(start);
        using (var scripted = EngineRuntimeService.StartScene(directory, start.Entities,
            start.Entities.Single(e => e.Id == playerSettings.Id), playerSettings.Speed,
            SceneMovementKeys.Read(start), graph: actionDraft.Compile()))
        {
            if (!scripted.HasHealthZones || scripted.PlayerHealth != 70 ||
                scripted.InspectLogic()?.Variables.Single(v => v.Id == initialHealth).Value != 100)
                throw new Exception("Graph start health or pre-command snapshot");
            scripted.SetPaused(true); scripted.SetPreviewFocus(true); scripted.SetMovementKey(3, true);
            for (int tick = 0; tick < 240 && !scripted.GameEnded && scripted.PendingScene is null; tick++) scripted.Step();
            if (!scripted.GameWon || scripted.GameLost || scripted.PendingScene is not null || scripted.PlayerHealth != 75 || scripted.LogicStatus != "Выход из зоны")
                throw new Exception("Graph exit, win overrides portal and applies health");
            var inspection = scripted.InspectLogic();
            if (inspection is null || inspection.EventType != "GraphTrigger" || inspection.EntityId != portalId ||
                !inspection.Trace.Any(n => n.Type == GraphNodeTypes.Win) || scripted.LogicRevision < 3 ||
                inspection.Variables.Single(v => v.Id == portalHealth).Value != 55 ||
                inspection.Variables.Single(v => v.Id == portalCollected).Value != scripted.CollectedCount ||
                inspection.Variables.Single(v => v.Id == portalGoal).Value != scripted.GoalCount)
                throw new Exception("Graph preview inspection");
        }

        using var retry = Start(start, saved);
        if (retry.SessionState.Read("Экспедиция.Этап") != 1 || retry.InspectLogic()?.Variables.Single(v => v.Name == "Этап").Value != 1)
            throw new Exception("Adventure shared checkpoint not restored");
        if (retry.GameEnded || retry.PlayerHealth != 100 ||
            !retry.GameStatus().Contains(EditorLocalization.Get("GameCheckpoint")))
            throw new Exception("Adventure checkpoint retry");
        retry.Dispose();

        // Persist the real reached checkpoint, then reopen the standalone UI and explicitly load/save it.
        string saveRoot = Path.Combine(Path.GetTempPath(), "forge-game-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(saveRoot);
        try
        {
            var store = new ProjectForge.Gameplay.CheckpointSaveStore(saveRoot, project.ProjectId);
            var data = GameCheckpointPersistence.Capture(project.ProjectId, start.SceneId, saved!);
            store.Save(data);
            var automatic = ProjectForge.Gameplay.CheckpointSaveStore.Autosave(saveRoot, project.ProjectId);
            var observer = new GameCheckpointAutosave(automatic, project.ProjectId);
            var enabled = SceneCheckpointAutosave.Write(start, true);
            var disabled = SceneCheckpointAutosave.Write(enabled, false);
            if (SceneCheckpointAutosave.Read(start) || !SceneCheckpointAutosave.Read(enabled) ||
                SceneCheckpointAutosave.Read(disabled) || ReferenceEquals(start.Settings, enabled.Settings))
                throw new Exception("Scene autosave opt-in and undo isolation");
            using (var ordinary = Start(disabled))
            {
                ordinary.SetMovementKey(3, true);
                for (int tick = 0; tick < 240 && !ordinary.HasCheckpoint; tick++) ordinary.Step();
                if (!ordinary.HasCheckpoint || observer.Observe(ordinary, disabled) || automatic.Exists())
                    throw new Exception("Disabled scene wrote an autosave");
            }
            using (var watched = Start(enabled))
            {
                watched.SetMovementKey(3, true);
                for (int tick = 0; tick < 240 && !watched.HasCheckpoint; tick++) watched.Step();
                if (!observer.Observe(watched, enabled) || !automatic.Exists() ||
                    observer.Observe(watched, enabled) || automatic.Load().ZoneId != data.ZoneId)
                    throw new Exception("Autosave did not process a new checkpoint exactly once");
            }
            using (var resumed = Start(enabled, saved))
            {
                resumed.Step();
                if (observer.Observe(resumed, enabled) || resumed.CheckpointRevision != 0)
                    throw new Exception("Restored checkpoint was automatically resaved");
            }
            if (store.Load().ZoneId != data.ZoneId) throw new Exception("Autosave replaced a manual slot");
            var restored = GameCheckpointPersistence.Restore(project.ProjectId, levels, store.Load());
            if (restored.Scene.SceneId != start.SceneId || restored.Checkpoint.SharedState?.Read("Экспедиция.Этап") != 1)
                throw new Exception("Persisted checkpoint mapping");
            try
            {
                _ = GameCheckpointPersistence.Restore(project.ProjectId, levels, data with { ZoneId = Guid.NewGuid() });
                throw new Exception("Missing checkpoint accepted");
            }
            catch (InvalidDataException) { }
            var game = RuntimePreviewWindow.OpenGame(project.ProjectFilePath, saveRoot);
            try
            {
                game.Show();
                await Task.Delay(120);
                Button Find(string key) => game.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content?.ToString() == EditorLocalization.Get(key));
                var load = Find("GameLoadCheckpoint");
                var saveButton = Find("GameSaveCheckpoint");
                if (load.IsVisible || saveButton.IsVisible) throw new Exception("Save controls visible during gameplay");
                game.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
                if (!load.IsVisible || !load.IsEnabled || saveButton.IsEnabled) throw new Exception("Initial checkpoint pause menu");
                load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(120);
                if (load.IsVisible || !game.Title!.EndsWith(start.Name) ||
                    !game.GetVisualDescendants().OfType<TextBlock>().Any(text =>
                        text.IsVisible && text.Text?.Contains(EditorLocalization.Get("GameCheckpoint")) == true))
                    throw new Exception("Standalone persisted checkpoint restore");
                game.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape });
                if (!saveButton.IsVisible || !saveButton.IsEnabled) throw new Exception("Reached checkpoint save menu");
                saveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (store.Load().ZoneId != data.ZoneId || !game.GetVisualDescendants().OfType<TextBlock>().Any(text =>
                    text.IsVisible && text.Text == EditorLocalization.Get("GameSaveDone")))
                    throw new Exception("Standalone explicit checkpoint save");
                // Invalid slot must preserve the paused game, rather than tearing down its World.
                File.WriteAllText(Path.Combine(saveRoot, "ProjectForge", "Saves", project.ProjectId.ToString("N"), "checkpoint.json"), "{bad");
                load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!saveButton.IsEnabled || !load.IsVisible) throw new Exception("Failed load discarded active world");
                saveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (store.Load().ZoneId != data.ZoneId) throw new Exception("Game could not recover corrupt slot");
                var selector = game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
                if(game.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="Physics3DSegmentFilter"))
                    throw new Exception("Editor segment inspector attached to standalone game");
                if (!selector.IsVisible || selector.SelectedIndex != 0) throw new Exception("Default save slot");
                selector.SelectedIndex = 1;
                if (load.IsEnabled || !saveButton.IsEnabled) throw new Exception("Empty save slot controls");
                var original = File.ReadAllBytes(Path.Combine(saveRoot, "ProjectForge", "Saves", project.ProjectId.ToString("N"), "checkpoint.json"));
                saveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var second = new ProjectForge.Gameplay.CheckpointSaveStore(saveRoot, project.ProjectId, 2);
                if (!load.IsEnabled || second.Load().ZoneId != data.ZoneId ||
                    !File.ReadAllBytes(Path.Combine(saveRoot, "ProjectForge", "Saves", project.ProjectId.ToString("N"), "checkpoint.json")).SequenceEqual(original))
                    throw new Exception("Standalone slot independence");
                selector.SelectedIndex = 2;
                if (load.IsEnabled) throw new Exception("Third empty slot became occupied");
                selector.SelectedIndex = ProjectForge.Gameplay.CheckpointSaveStore.SlotCount;
                if (!load.IsEnabled || saveButton.IsEnabled) throw new Exception("Autosave slot is not load-only");
                selector.SelectedIndex = 0;
                if (!load.IsEnabled) throw new Exception("First slot disappeared");
            }
            finally { game.Close(); }
        }
        finally { Directory.Delete(saveRoot, true); }
    }

    /// <summary>Play the camera tutorial through both sensors, leaving and re-entering the first in reverse.</summary>
    private async Task VerifyCameraExampleAsync(DirectoryInfo root)
    {
        var source = Path.GetFullPath("samples/2D-Demo");
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Проверка камеры", source, cameraExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var graph = await ProjectService.LoadSceneGraphAsync(project, scene) ?? throw new Exception("Camera example has no graph");
        var camera = SceneCamera.Read(scene);
        var player = ScenePlayer.Read(scene);
        var actor = scene.Entities.Single(e => e.Id == player.Id);
        var beacon = scene.Entities.Single(e => SceneBox2D.Read(e)?.TriggerAction == 3);
        if (!camera.Profile.Limited || camera.Target != player.Id ||
            scene.Entities.Count(GraphEditorWindow.IsCameraZone) != 2 || GraphEditorWindow.IsCameraZone(beacon) ||
            GraphEditorWindow.IsCameraZone(SceneBox2D.Write(actor, new SceneBox2D(30, 30, IsTrigger: true, TriggerAction: 1))))
            throw new Exception("Camera template configuration");
        var folder = Path.GetDirectoryName(project.ProjectFilePath)!;
        var ridge = scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/Tour-Ridge.png");
        var mist = scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/Tour-Mist.png");
        if (SceneSpritePresentation.Read(ridge) != new SceneSpritePresentation(70, 25, 45, -20) ||
            SceneSpritePresentation.Read(mist) != new SceneSpritePresentation(0, 55, 75, -10) ||
            SceneBox2D.Read(ridge) is not null || SceneBox2D.Read(mist) is not null ||
            scene.Entities.Take(2).Select(e => e.Id).SequenceEqual([ridge.Id, mist.Id]) == false ||
            File.Exists(Path.Combine(source, "Assets/Sprites/Tour-Ridge.png")) || File.Exists(Path.Combine(source, "Assets/Sprites/Tour-Mist.png")))
            throw new Exception("Parallax tutorial altered source or collision state");
        foreach (var prop in new[] { ridge, mist })
        {
            using var image = new Avalonia.Media.Imaging.Bitmap(Path.Combine(folder, ForgeSceneSprite2D.ReadAssetPath(prop)!));
            if (image.PixelSize != new PixelSize(256, 128)) throw new Exception("Landscape template image");
        }
        using var world = EngineRuntimeService.StartScene(folder, scene.Entities, actor, player.Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(folder, world, camera);
        preview.Show();
        try
        {
            await Task.Delay(100);
            world.SetPreviewFocus(true);
            preview.SetPlaybackState(true);
            preview.Render(world.CaptureSnapshot());
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F9 });
            // Validate the same view that F5 presents after each batch of deterministic steps.
            void Walk(int direction, int ticks, double expectedZoom, string name)
            {
                world.SetMovementKey(direction, true);
                for (int tick = 0; tick < ticks && !world.GameEnded; tick++) world.Step();
                world.SetMovementKey(direction, false);
                preview.Render(world.CaptureSnapshot(), ticks / 60.0);
                if (Math.Abs(preview.CameraZoom - expectedZoom) > 1e-8 ||
                    preview.CameraInspection?.Contains(name, StringComparison.Ordinal) != true)
                    throw new Exception($"Camera example expected {name} at {expectedZoom}, got {preview.CameraInspection}");
            }
            if (world.CaptureSnapshot().Single(e => e.Id == mist.Id).Presentation?.OpacityPercent != 0)
                throw new Exception("Mist should start transparent");
            Walk(3, 70, 1.5, actor.Name);
            if (world.CaptureSnapshot().Single(e => e.Id == mist.Id).Presentation is not { OpacityPercent: 100, RenderLayer: -10 } ||
                world.CaptureSnapshot().Single(e => e.Id == ridge.Id).Presentation != new SceneSpritePresentation(70, 25, 45, -20))
                throw new Exception("Mist fade or background appearance");
            await Task.Delay(80);
            CaptureTestWindow(preview, "camera-tutorial");
            Walk(3, 35, 1, actor.Name);
            Walk(1, 25, 1.5, actor.Name);
            Walk(3, 30, 1, actor.Name);
            Walk(3, 45, 0.65, beacon.Name);
            Walk(3, 35, 1, actor.Name);
            Walk(3, 50, 1, actor.Name);
            if (!world.GameWon || world.GameLost || world.InspectLogic()?.Error != null)
                throw new Exception("Could not complete the camera example");
        }
        finally { preview.Close(); }
    }

    /// <summary>Checks sprite references, unsaved overlay, missing assets and no destructive audit changes.</summary>
    private async Task VerifySpriteAuditAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Проверка спрайтов", Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.LoadMainSceneAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var source = Path.Combine(directory, "Assets/Sprites/crystal.png");
        foreach (var name in new[] { "unused.png", "hud-only.png", "prefab-only.png" })
            File.Copy(source, Path.Combine(directory, "Assets/Sprites", name));
        await _projectService.CreatePrefabAsync(project, "Audit", ForgeSceneSprite2D.Write(new ForgeSceneEntity
        { Id = Guid.NewGuid(), Name = "Prefab only" }, "Assets/Sprites/prefab-only.png"));
        var hudPicture = new HudImage { Id = Guid.NewGuid(), Text = "Знак", AssetPath = "Assets/Sprites/hud-only.png",
            Anchor = HudAnchor.TopLeft, OffsetX = 0, OffsetY = 0, Width = 32, Height = 32, FontSize = 12, Color = "#FFFFFF" };
        var active = SceneHud.Write(scene with { Entities = scene.Entities.Append(ForgeSceneSprite2D.Write(new ForgeSceneEntity
        { Id = Guid.NewGuid(), Name = "Missing fixture" }, "Assets/Sprites/missing.png")).ToArray() },
            HudDocument.Empty with { Images = [hudPicture] });
        var before = File.ReadAllBytes(scene.SceneFilePath);
        var rows = await _projectService.InspectSpriteAssetsAsync(project, active);
        AssetAuditEntry Row(string file) => rows.Single(r => r.AssetPath == "Assets/Sprites/" + file);
        if (Row("unused.png").Status != AssetAuditStatus.NoKnownReferences ||
            Row("missing.png").Status != AssetAuditStatus.MissingOrUnsafe ||
            Row("hud-only.png").Status != AssetAuditStatus.Used || !Row("hud-only.png").References.Any(r => r.Contains("HUD")) ||
            Row("prefab-only.png").Status != AssetAuditStatus.Used || !Row("prefab-only.png").References.Any(r => r.StartsWith("Prefabs/")) ||
            Row("robot-02.png").Status != AssetAuditStatus.Used || !Row("robot-02.png").References.Any(r => r.Contains("Animation")) ||
            !before.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) || !File.Exists(Path.Combine(directory, "Assets/Sprites/unused.png")))
            throw new Exception("Sprite audit classification or mutation");
        var saved = await _projectService.InspectSpriteAssetsAsync(project);
        if (saved.Any(r => r.AssetPath.EndsWith("/missing.png")) || saved.Single(r => r.AssetPath.EndsWith("/hud-only.png")).Status != AssetAuditStatus.NoKnownReferences)
            throw new Exception("Sprite audit ignored saved versus unsaved scope");
        var dialog = new AssetAuditWindow(rows);
        dialog.Show(this);
        await Task.Delay(100);
        dialog.Close();
    }

    /// <summary>Cross-family dependencies search both resource identity and authored references without saving or deleting.</summary>
    private async Task VerifyDependencySearchAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Dependency search",Path.GetFullPath("samples/2D-Demo"));
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Дерево зависимости",Sound=new("Assets/Audio/dependency-missing.wav",50)};
        var unused=new ForgeMaterial{Id=Guid.NewGuid(),Name="Без ссылок"};
        project=project with{Materials=[material,unused]};await _projectService.SaveAsync(project);
        string unusedSprite=Path.Combine(directory,"Assets/Sprites/dependency-unused.png");
        File.Copy(Path.Combine(directory,"Assets/Sprites/crystal.png"),unusedSprite);
        var actor=SceneMaterials.Assign(ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Цель поиска"}, "Assets/Sprites/dependency-missing.png"),material);
        var active=scene with{Entities=scene.Entities.Append(actor).ToArray()};
        var before=Directory.GetFiles(directory,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var snapshot=await _projectService.InspectDependenciesAsync(project,active);
        if(snapshot.Issues.Length!=0)throw new Exception("Dependency search unexpected incomplete result: "+string.Join(";",snapshot.Issues));
        DependencyResourceRow[] Search(string query,DependencyResourceKind? kind=null,AssetAuditStatus? status=null)=>
            ProjectDependencySearch.Filter(snapshot.Rows,kind,status,query);
        if(Search(actor.Id.ToString("D")).Select(x=>x.Kind).ToHashSet().SetEquals([DependencyResourceKind.Sprite,DependencyResourceKind.Material])!=true||
            Search("ДЕРЕВО "+material.Id.ToString("D")).Select(x=>x.Kind).ToHashSet().SetEquals([DependencyResourceKind.Material,DependencyResourceKind.Audio])!=true||
            Search("dependency-missing",null,AssetAuditStatus.MissingOrUnsafe).Length!=2||
            Search("dependency-unused",DependencyResourceKind.Sprite,AssetAuditStatus.NoKnownReferences).Length!=1||
            Search(unused.Id.ToString("D"),DependencyResourceKind.Material,AssetAuditStatus.NoKnownReferences).Length!=1)
            throw new Exception("Dependency search family, UUID, reference, status or unsaved scene classification");
        if(before.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||!File.Exists(unusedSprite))throw new Exception("Dependency audit changed files");
        await ShowProjectAsync(project);
        _currentScene=active;ResetHistory();RefreshHierarchy(actor.Id);
        var reportTask=ShowDependencySearchAsync();DependencySearchWindow? window=null;
        for(int i=0;i<150&&window is null;i++){await Task.Delay(20);window=OwnedWindows.OfType<DependencySearchWindow>().FirstOrDefault(w=>w.IsVisible);}
        if(window is null)throw new Exception("Dependency menu did not create its report");
        try
        {
            T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            var search=Find<TextBox>("DependencySearchText");var list=Find<ListBox>("DependencyRows");
            search.Text=actor.Id.ToString("D");await Task.Delay(60);
            if(list.Items.Count!=2||Find<TextBox>("DependencyDetail").Text?.Contains(actor.Name)!=true)throw new Exception("Dependency authoring UUID report");
            Find<ComboBox>("DependencyKind").SelectedIndex=3;await Task.Delay(60);
            if(list.Items.Count!=1||Find<TextBox>("DependencyDetail").Text?.Contains(material.Id.ToString("D"))!=true)
                throw new Exception("Dependency family filter");
            Find<ComboBox>("DependencyKind").SelectedIndex=0;
            search.Text="dependency-missing";Find<ComboBox>("DependencyStatus").SelectedIndex=3;
            await Task.Delay(100);
            if(list.Items.Count!=2)throw new Exception("Dependency missing resources report");
            CaptureTestWindow(window,"dependency-search");
        }finally{window.Close();await reportTask;}
        if(!ReferenceEquals(active,_currentScene)||_history.CanUndo||before.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Dependency report changed authoring state or disk");
        var largeRows=Enumerable.Range(0,ProjectDependencySearch.MaxDisplayedRows+1).Select(index=>new DependencyResourceRow(DependencyResourceKind.Sprite,
            new AssetAuditEntry("Assets/Sprites/fixture-"+index+".png",AssetAuditStatus.Used,
                index==ProjectDependencySearch.MaxDisplayedRows?Enumerable.Range(0,ProjectDependencySearch.MaxDisplayedReferences+1)
                    .Select(n=>n==ProjectDependencySearch.MaxDisplayedReferences?"late-reference-uuid":"Known "+n).ToArray():[]))).ToArray();
        var large=new DependencySearchWindow(new(largeRows,[]));large.Show(this);
        try
        {
            await Task.Delay(60);
            var results=large.GetVisualDescendants().OfType<ListBox>().Single(x=>x.Name=="DependencyRows");
            var query=large.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name=="DependencySearchText");
            var detail=large.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name=="DependencyDetail");
            if(results.Items.Count!=ProjectDependencySearch.MaxDisplayedRows)throw new Exception("Dependency UI result bound");
            query.Text="late-reference-uuid";await Task.Delay(60);
            if(results.Items.Count!=1||detail.Text?.Contains("late-reference-uuid")!=true||
                !detail.Text.Contains(EditorLocalization.Format("DependencyReferenceLimit",ProjectDependencySearch.MaxDisplayedReferences)))
                throw new Exception("Dependency search did not surface a reference beyond initial bounds");
        }finally{large.Close();}
        // Break only the sprite audit's auxiliary catalog. The two valid audit families must remain available.
        var brushPath=Path.Combine(directory,TileBrushStore.RelativePath);
        var prior=File.Exists(brushPath)?File.ReadAllBytes(brushPath):null;
        Directory.CreateDirectory(Path.GetDirectoryName(brushPath)!);
        File.WriteAllText(brushPath,"not-json");
        try
        {
            var partial=await _projectService.InspectDependenciesAsync(project,active);
            if(partial.Issues.Length!=1||partial.Issues[0].Kind!=DependencyResourceKind.Sprite||
                partial.Rows.Any(row=>row.Kind==DependencyResourceKind.Sprite)||
                !partial.Rows.Any(row=>row.Kind==DependencyResourceKind.Audio)||!partial.Rows.Any(row=>row.Kind==DependencyResourceKind.Material))
                throw new Exception("Partial dependency audit incorrectly hid successful families");
            var partialWindow=new DependencySearchWindow(partial);partialWindow.Show(this);
            try
            {
                await Task.Delay(100);
                if(!partialWindow.GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Name=="DependencyIssues").IsVisible)
                    throw new Exception("Incomplete dependency report warning hidden");
            }finally{partialWindow.Close();}
            if(File.ReadAllText(brushPath)!="not-json")throw new Exception("Dependency report repaired an invalid file without permission");
        }finally{if(prior is null)File.Delete(brushPath);else File.WriteAllBytes(brushPath,prior);}
    }

    /// <summary>Scene dependencies combine startup, portal and saved graph links; incomplete graphs do not imply absence.</summary>
    private async Task VerifySceneDependencySearchAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Scene dependency search");
        var main=await _projectService.LoadMainSceneAsync(project);
        var target=await _projectService.CreateSceneAsync(project,"Пещера");
        var unused=await _projectService.CreateSceneAsync(project,"Без переходов");
        var missing=Guid.NewGuid();
        ForgeSceneEntity Portal(Guid id,string name,bool enabled=true)=>SceneBox2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},
            new SceneBox2D(10,12,IsTrigger:true,TriggerAction:7,TargetScene:id));
        var disabled=Portal(target.SceneId,"Отключённый переход",false);
        var broken=Portal(missing,"Потерянная цель");
        var self=Portal(main.SceneId,"В себя");
        var draft=new SceneGraphDraft(MessageGraph("Переход"),ProjectService.GraphTriggers(main),[target.SceneId]);
        var travel=draft.AddNode(GraphNodeTypes.ChangeScene,200,70);
        draft.SetProperties(travel,"",target.SceneId,0);
        draft.Connect(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id,"out",travel);
        draft.Connect(travel,"out",draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        await ProjectService.SaveSceneGraphAsync(project,main,draft.Document,null);
        var active=main with{Entities=[disabled,broken,self]};
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var before=Directory.GetFiles(directory,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var result=await _projectService.InspectDependenciesAsync(project,active);
        var rows=result.Rows.Where(row=>row.Kind==DependencyResourceKind.Scene).ToArray();
        AssetAuditEntry Scene(Guid id)=>rows.Single(row=>row.Entry.AssetPath.StartsWith("Scenes/")&&row.Entry.AssetPath.EndsWith(id.ToString("D"))).Entry;
        if(result.Issues.Length!=0||Scene(main.SceneId).Status!=AssetAuditStatus.Used||
            !Scene(main.SceneId).References.Single().Contains(EditorLocalization.Get("DependencySceneStartup"))||
            Scene(target.SceneId).References.Length!=2||!Scene(target.SceneId).References.Any(r=>r.Contains(disabled.Id.ToString("D"))&&r.Contains(EditorLocalization.Get("SceneEventsDisabled")))||
            !Scene(target.SceneId).References.Any(r=>r.Contains(travel.ToString("D")))||
            Scene(unused.SceneId).Status!=AssetAuditStatus.NoKnownReferences||
            rows.Count(row=>row.Entry.Status==AssetAuditStatus.MissingOrUnsafe)!=2||
            !ProjectDependencySearch.Filter(rows,DependencyResourceKind.Scene,AssetAuditStatus.MissingOrUnsafe,missing.ToString("D")).Single().Entry.References.Single().Contains(broken.Id.ToString("D")))
            throw new Exception("Scene dependency startup, graph, unsaved disabled portal or invalid link classification");
        var window=new DependencySearchWindow(result);window.Show(this);
        try
        {
            await Task.Delay(60);
            T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            Find<ComboBox>("DependencyKind").SelectedIndex=4;
            Find<TextBox>("DependencySearchText").Text=target.SceneId.ToString("D");
            await Task.Delay(100);
            if(Find<ListBox>("DependencyRows").Items.Count!=1||Find<TextBox>("DependencyDetail").Text?.Contains(travel.ToString("D"))!=true||
                !Find<TextBox>("DependencyDetail").Text!.Contains(disabled.Id.ToString("D")))
                throw new Exception("Scene dependency search window omitted incoming source identities");
            CaptureTestWindow(window,"scene-dependency-search");
        }finally{window.Close();}
        if(before.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))throw new Exception("Scene dependency scan changed project files");
        string graphFile=Path.Combine(directory,ProjectService.SceneGraphRelative(main.SceneId));
        byte[] source=File.ReadAllBytes(graphFile);
        File.WriteAllText(graphFile,"{broken");
        try
        {
            var partial=await _projectService.InspectDependenciesAsync(project,active);
            var partialScenes=partial.Rows.Where(row=>row.Kind==DependencyResourceKind.Scene).ToArray();
            if(!partial.Issues.Any(issue=>issue.Kind==DependencyResourceKind.Scene)||
                partialScenes.Any(row=>row.Entry.Status==AssetAuditStatus.NoKnownReferences)||
                !partialScenes.Any(row=>row.Entry.Status==AssetAuditStatus.Used&&row.Entry.References.Any(r=>r.Contains(disabled.Id.ToString("D"))))||
                !partialScenes.Any(row=>row.Entry.Status==AssetAuditStatus.MissingOrUnsafe&&row.Entry.References.Any(r=>r.Contains(broken.Id.ToString("D"))))||
                File.ReadAllText(graphFile)!="{broken")
                throw new Exception("Incomplete scene references were hidden or falsely classified as unlinked");
        }finally{File.WriteAllBytes(graphFile,source);}
    }

    /// <summary>Material usage includes saved/unsaved scenes, archived objects, all branch members and exact prefab revisions without mutation.</summary>
    private async Task VerifyMaterialAuditAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Material usage");
        ForgeMaterial Material(string name) => new() { Id = Guid.NewGuid(), Name = name, Tint = "#82CFE8", Opacity = 45 };
        var used = Material("Saved"); var unsaved = Material("Unsaved"); var archive = Material("Archive");
        var childMaterial = Material("Branch child"); var revision = Material("Backup only"); var unused = Material("Unused");
        var missing = Material("Missing");
        project = project with { Materials = [used, unsaved, archive, childMaterial, revision, unused] };
        await _projectService.SaveAsync(project);
        ForgeSceneEntity Make(string name, ForgeMaterial? material = null, Guid? parent = null)
        {
            var entity = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent, Enabled = false },
                new ForgeTransform2D(0, 0, 0, 1, 1));
            return material is null ? entity : SceneMaterials.Assign(entity, material);
        }
        var main = await _projectService.LoadMainSceneAsync(project);
        var savedObject = Make("Disk", used);
        main = main with { Entities = [savedObject] };
        await _projectService.SaveSceneAsync(project, main);
        var archiveScene = await _projectService.CreateSceneAsync(project, "Archived material");
        archiveScene = archiveScene with { Entities = [Make("Archived", archive)] };
        await _projectService.SaveSceneAsync(project, archiveScene);
        await _projectService.ArchiveSceneAsync(project, main, archiveScene.SceneId);
        var parent = Make("Branch root"); var child = Make("Branch child", childMaterial, parent.Id);
        string branch = await _projectService.CreateBranchPrefabAsync(project, "Material branch", [parent, child], parent.Id);
        string single = await _projectService.CreatePrefabAsync(project, "Material revision", Make("Old material", revision));
        var plan = await _projectService.PreparePrefabReplacementAsync(project, single, Make("New value"));
        string backup = Path.GetFileName((await _projectService.ApplyPrefabReplacementAsync(project, plan))!);
        var firstEditor = Make("Editor first", unsaved);
        var secondEditor = Make("Other hidden", unsaved);
        var missingEditor = Make("Unknown", missing);
        var noMaterial = Make("Unassigned");
        var active = main with { Entities = [firstEditor, secondEditor, missingEditor, noMaterial] };
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var before = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var rows = await _projectService.InspectMaterialsAsync(project, active);
        AssetAuditEntry Row(ForgeMaterial material) => rows.Single(r => r.AssetPath.EndsWith(material.Id.ToString("D")));
        bool Has(ForgeMaterial material, string scope) => Row(material).Status == AssetAuditStatus.Used &&
            Row(material).References.Any(reference => reference.StartsWith(scope, StringComparison.Ordinal));
        if (!Has(used, "Scenes/Main.forgeScene") || !Has(unsaved, "Scenes/Main.forgeScene [" + EditorLocalization.Get("MaterialAuditActive") + "]") ||
            !Has(archive, "Scenes/Archive/") || !Has(childMaterial, "Prefabs/" + branch) ||
            !Has(revision, "Prefabs/" + backup) || Row(unused).Status != AssetAuditStatus.NoKnownReferences ||
            Row(missing).Status != AssetAuditStatus.MissingOrUnsafe ||
            !Row(missing).References.Any(r => r.Contains("Unknown")) ||
            before.Any(pair => !File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)) ||
            Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Length != before.Count)
            throw new Exception("Material reference coverage or audit mutation");
        var savedRows = await _projectService.InspectMaterialsAsync(project);
        if (savedRows.Any(r => r.AssetPath.EndsWith(missing.Id.ToString("D"))) ||
            savedRows.Single(r => r.AssetPath.EndsWith(unsaved.Id.ToString("D"))).Status != AssetAuditStatus.NoKnownReferences)
            throw new Exception("Material audit saved/unsaved distinction");
        var dialog = new AssetAuditWindow(rows, AssetAuditKind.Material);
        dialog.Show(this); await Task.Delay(60);
        var list = dialog.GetVisualDescendants().OfType<ListBox>().Single(control => control.Name == "AssetAuditList");
        var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(control => control.Name == "AssetAuditSearch");
        search.Text = childMaterial.Id.ToString("D");
        await Task.Delay(30);
        if (list.Items.Count != 1 || !dialog.GetVisualDescendants().OfType<TextBox>().Single(control => control.Name == "AssetAuditDetail").Text!.Contains(branch))
            throw new Exception("Material audit report search");
        dialog.Close();
        await ShowProjectAsync(project);
        _currentScene = active; RefreshHierarchy();
        var reportTask = ShowMaterialAuditAsync();
        AssetAuditWindow? actual = null;
        for (int i = 0; i < 100 && actual is null; i++)
        {
            await Task.Delay(20);
            actual = OwnedWindows.OfType<AssetAuditWindow>().FirstOrDefault(w => w.IsVisible);
        }
        if (actual is null || actual.Title != EditorLocalization.Get("MaterialAudit"))
            throw new Exception("Material audit command did not open report");
        actual.Close(); await reportTask;
        if (!ReferenceEquals(active, _currentScene)) throw new Exception("Material audit UI changed scene");
        var libraryTask = EditMaterialsAsync(unsaved.Id);
        MaterialLibraryWindow? library = null;
        for (int i = 0; i < 100 && library is null; i++)
        {
            await Task.Delay(20);
            library = OwnedWindows.OfType<MaterialLibraryWindow>().FirstOrDefault(w => w.IsVisible);
        }
        if (library is null) throw new Exception("Material reference library unavailable");
        T Find<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        var referenceButton = Find<Button>(library, "MaterialLibraryReferences");
        var draftName = Find<TextBox>(library, "MaterialLibraryName");
        draftName.Text = "Unsaved draft text";
        if (!referenceButton.IsEnabled) throw new Exception("Saved material references unavailable");
        referenceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AssetAuditWindow? lookup = null;
        for (int i = 0; i < 100 && lookup is null; i++)
        {
            await Task.Delay(20);
            lookup = library.OwnedWindows.OfType<AssetAuditWindow>().FirstOrDefault(w => w.IsVisible);
        }
        if (lookup is null || Find<TextBox>(lookup, "AssetAuditSearch").Text != unsaved.Id.ToString("D") ||
            Find<ListBox>(lookup, "AssetAuditList").Items.Count != 1 ||
            !Find<TextBox>(lookup, "AssetAuditDetail").Text!.Contains("Editor"))
            throw new Exception("Material library reference lookup did not filter the selected stable UUID");
        Find<TextBox>(lookup, "AssetAuditSearch").Text = "";
        await Task.Delay(30);
        if (Find<ListBox>(lookup, "AssetAuditList").Items.Count != rows.Length)
            throw new Exception("Material reference filter cannot be cleared");
        lookup.Close();
        for (int i = 0; i < 100 && !referenceButton.IsEnabled; i++) await Task.Delay(20);
        if (draftName.Text != "Unsaved draft text" || !referenceButton.IsEnabled || !ReferenceEquals(active, _currentScene))
            throw new Exception("Reference lookup changed draft or selection");
        Find<Button>(library, "MaterialLibraryDuplicate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (referenceButton.IsEnabled) throw new Exception("New unsaved material allowed persisted-reference lookup");
        Find<Button>(library, "MaterialLibraryCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await libraryTask;
        if (_currentProject!.Materials.Single(m => m.Id == unsaved.Id).Name != unsaved.Name ||
            !ReferenceEquals(active, _currentScene) || before.Any(pair => !File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)))
            throw new Exception("Reference lookup or cancelled draft changed project files");
        RefreshHierarchy(firstEditor.Id);
        SceneHierarchySearch.Text = "Editor first";
        _hiddenObjects.Add(secondEditor.Id); _fixedObjects.Add(secondEditor.Id);
        if (!SelectMatchingMaterialObjects() || !SelectedIds().ToHashSet().SetEquals([firstEditor.Id, secondEditor.Id]) ||
            !string.IsNullOrEmpty(SceneHierarchySearch.Text) || !_hiddenObjects.Contains(secondEditor.Id) ||
            !_fixedObjects.Contains(secondEditor.Id) || !ReferenceEquals(active, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Material-based selection skipped an object, failed to clear filter or changed authored state");
        NavigateSelection(-1);
        if (!SelectedIds().SequenceEqual([firstEditor.Id])) throw new Exception("Material selection navigation history");
        RefreshHierarchy(selectionIds: [firstEditor.Id, missingEditor.Id]);
        if (!SelectMatchingMaterialObjects() || !SelectedIds().ToHashSet().SetEquals([firstEditor.Id, secondEditor.Id, missingEditor.Id]))
            throw new Exception("Material group selection union or missing UUID");
        RefreshHierarchy(noMaterial.Id);
        if (SelectMatchingMaterialObjects() || !SelectedIds().SequenceEqual([noMaterial.Id]))
            throw new Exception("Unassigned objects should not match");
        _hiddenObjects.Remove(secondEditor.Id); _fixedObjects.Remove(secondEditor.Id);

        string bad = Path.Combine(directory, "Prefabs", "Broken.forgePrefab");
        await File.WriteAllTextAsync(bad, "{broken");
        bool rejected = false;
        try { _ = await _projectService.InspectMaterialsAsync(project, active); }
        catch (Exception error) when (error is JsonException or InvalidDataException) { rejected = true; }
        if (!rejected) throw new Exception("Incomplete audit falsely labelled unused materials");
    }

    /// <summary>Single and branch templates preserve material identity, and library appearance changes are not local prefab overrides.</summary>
    private async Task VerifyMaterialPrefabAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Materials in prefab");
        var first = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Glass", Tint = "#82CFE8", Opacity = 45 };
        var second = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Fire", Tint = "#FF8038", Opacity = 80, Blend = 1 };
        project = project with { Materials = [first, second] };
        await _projectService.SaveAsync(project);
        ForgeSceneEntity Make(string name, Guid? parent = null) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent }, new ForgeTransform2D(0, 0, 0, 1, 1));
        var parent = Make("Parent"); var child = SceneMaterials.Assign(Make("Child", parent.Id), first);
        var source = SceneMaterials.Assign(Make("Single"), first);
        string branch = await _projectService.CreateBranchPrefabAsync(project, "Branch material", [parent, child], parent.Id);
        string single = await _projectService.CreatePrefabAsync(project, "Single material", source);
        var instance = await _projectService.InstantiateLinkedPrefabAsync(project, single);
        if (SceneMaterials.Read(instance) != first.Id || PrefabInstanceRules.CountOverrides(instance) != 0)
            throw new Exception("Linked material initial signature");
        var updated = first with { Tint = "#112233", Opacity = 60, Blend = 1 };
        project = project with { Materials = [updated, second] };
        await _projectService.SaveAsync(project);
        var resolved = SceneMaterials.ResolvePrefabEntity(instance, project.Materials);
        if (PrefabInstanceRules.CountOverrides(resolved) != 0 ||
            SceneSpritePresentation.Read(resolved) is not { TintRgb: 0x112233, OpacityPercent: 60, BlendMode: 1 })
            throw new Exception("Material cache became local override");
        var branchCopies = await _projectService.InstantiatePrefabEntitiesAsync(project, branch);
        var singleCopy = await _projectService.InstantiatePrefabAsync(project, single);
        if (SceneMaterials.Read(branchCopies[1]) != first.Id || branchCopies[1].ParentId != branchCopies[0].Id ||
            SceneSpritePresentation.Read(branchCopies[1]) is not { TintRgb: 0x112233, OpacityPercent: 60, BlendMode: 1 } ||
            SceneSpritePresentation.Read(singleCopy) is not { TintRgb: 0x112233 })
            throw new Exception("Prefab used stale material cache");
        // Source changes inherit, but a locally chosen different material remains an override.
        var replacement = await _projectService.PreparePrefabReplacementAsync(project, single, SceneMaterials.Assign(Make("Replacement"), second));
        await _projectService.ApplyPrefabReplacementAsync(project, replacement);
        var refresh = await _projectService.RefreshLinkedPrefabAsync(project, resolved);
        if (SceneMaterials.Read(refresh.Entity) != second.Id || PrefabInstanceRules.CountOverrides(refresh.Entity) != 0 ||
            SceneSpritePresentation.Read(refresh.Entity) is not { TintRgb: 0xFF8038, OpacityPercent: 80, BlendMode: 1 })
            throw new Exception("Prefab did not inherit changed material ID");
        var local = SceneMaterials.Assign(refresh.Entity, updated);
        var held = await _projectService.RefreshLinkedPrefabAsync(project, local);
        if (SceneMaterials.Read(held.Entity) != updated.Id || PrefabInstanceRules.CountOverrides(held.Entity) != 1)
            throw new Exception("Local material override lost");
        var reset = await _projectService.PreparePrefabOverrideResetAsync(project, held.Entity);
        var restored = await _projectService.ApplyPrefabOverrideResetAsync(project, reset, new HashSet<string> { "visual" });
        if (SceneMaterials.Read(restored) != second.Id || PrefabInstanceRules.CountOverrides(restored) != 0)
            throw new Exception("Material override reset");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var batch = await _projectService.PreparePrefabBatchRefreshAsync(project, scene with { Entities = [resolved] }, new HashSet<Guid> { resolved.Id });
        if (batch.Changed != 1 || SceneMaterials.Read(batch.Entities.Single()) != second.Id)
            throw new Exception("Batch refresh did not resolve material");
        bool rejected = false;
        try { _ = await _projectService.InstantiatePrefabEntitiesAsync(project with { Materials = [second] }, branch); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected) throw new Exception("Branch inserted with missing material");
    }

    /// <summary>Search and duplicate in the actual material draft window; invalid edits cannot be hidden and cancel writes nothing.</summary>
    private async Task VerifyMaterialLibrarySearchCopyAsync()
    {
        var glass = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Стекло", Tint = "#82CFE8", Opacity = 45 };
        var wood = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Дерево", Tint = "#C58B55", Opacity = 100 };
        var metal = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Металл", Tint = "#B6C8D9", Opacity = 100 };
        var materials = new[] { glass, wood, metal };
        var window = new MaterialLibraryWindow(materials, true, glass.Id);
        var task = window.ShowDialog<MaterialLibraryWindow.Result?>(this);
        await Task.Delay(60);
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        var search = Find<TextBox>("MaterialLibrarySearch"); var list = Find<ListBox>("MaterialLibraryList");
        var name = Find<TextBox>("MaterialLibraryName"); var tint = Find<TextBox>("MaterialLibraryTint");
        var duplicate = Find<Button>("MaterialLibraryDuplicate"); var assign = Find<Button>("MaterialLibraryAssign");
        var add = Find<Button>("MaterialLibraryAdd");
        if (list.Items.Count != 3 || name.Text != glass.Name || !assign.IsEnabled) throw new Exception("Initial material selection");
        tint.Text = "#INVALID";
        search.Text = "дерево"; await Task.Delay(40);
        if (!string.IsNullOrEmpty(search.Text) || name.Text != glass.Name || list.Items.Count != 3)
            throw new Exception("Invalid draft was hidden by filter");
        tint.Text = "#112233";
        search.Text = wood.Id.ToString("N"); await Task.Delay(40);
        if (list.Items.Count != 1 || name.Text != wood.Name || tint.Text != wood.Tint)
            throw new Exception("UUID search selected wrong source row");
        name.Text = "Дерево тёмное"; tint.Text = "#334455";
        var opacity = Find<Slider>("MaterialLibraryOpacity"); opacity.Value = 72;
        duplicate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(40);
        if (!string.IsNullOrEmpty(search.Text) || list.Items.Count != 4 ||
            !name.Text!.Contains(EditorLocalization.Get("MaterialCopySuffix")) || tint.Text != "#334455" || opacity.Value != 72)
            throw new Exception("Duplicate lost draft values or filter not cleared");
        var duplicateName = name.Text;
        search.Text = "несуществующий материал"; await Task.Delay(40);
        if (list.Items.Count != 0 || assign.IsEnabled || duplicate.IsEnabled || !add.IsEnabled || name.IsEnabled)
            throw new Exception("Empty material search availability");
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(40);
        if (list.Items.Count != 5 || !string.IsNullOrEmpty(search.Text) || !assign.IsEnabled)
            throw new Exception("Add from empty filter");
        search.Text = duplicateName; await Task.Delay(40);
        if (list.Items.Count != 1 || name.Text != duplicateName)
            throw new Exception("Copy not searchable");
        assign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var result = await task ?? throw new Exception("Material draft not accepted");
        var copy = result.Materials.Single(m => m.Name == duplicateName);
        if (result.Materials.Length != 5 || result.Assign != copy.Id || materials.Any(m => m.Id == copy.Id) ||
            copy.Tint != "#334455" || copy.Opacity != 72 ||
            result.Materials.Single(m => m.Id == wood.Id).Name != "Дерево тёмное" ||
            result.Materials.Single(m => m.Id == glass.Id).Tint != "#112233" || materials[0] != glass || materials[1] != wood)
            throw new Exception("Material draft copy changed original identities or values");
        var cancelled = new MaterialLibraryWindow(materials, true, metal.Id);
        var cancelTask = cancelled.ShowDialog<MaterialLibraryWindow.Result?>(this); await Task.Delay(60);
        cancelled.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "MaterialLibraryDuplicate")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        cancelled.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "MaterialLibraryCancel")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (await cancelTask is not null || materials.Length != 3) throw new Exception("Cancelled copy modified source");
    }

    /// <summary>Physical material presets copy only density/friction/restitution to an existing dynamic body through the actual editor command.</summary>
    private async Task VerifyMaterialPhysicsAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Physics material preset");
        var visual = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Visual", Tint = "#82CFE8", Opacity = 45 };
        var preset = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Physical", Tint = "#C58B55", Physics = new(0.7, 0.6, 0.1) };
        project = project with { Materials = [visual, preset] };
        await _projectService.SaveAsync(project);
        await ShowProjectAsync(project);
        var originalShape = new SceneBox2D(30, 40, OffsetX: 2, Layer: 3, CollidesWith: 7, Dynamic: true,
            Density: 2, Friction: 0.35, Bounce: 0.2, Gravity: 2, FixedRotation: true, LinearDamping: 0.2, InitialVelocityX: 3);
        var entity = SceneBox2D.Write(SceneMaterials.Assign(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Body" }, new ForgeTransform2D(10, 20, 0, 1, 1)), visual), originalShape);
        if (SceneBox2D.Read(SceneMaterials.Assign(entity, preset)) != originalShape)
            throw new Exception("Visual assignment changed body");
        _currentScene = _currentScene! with { Entities = [entity] };
        RefreshHierarchy(entity.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Physics preset fixture save");
        ResetHistory(); RefreshHierarchy(entity.Id);
        var baseline = _currentScene;
        async Task<MaterialLibraryWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<MaterialLibraryWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Material library did not open");
        }
        var task = EditMaterialsAsync(preset.Id); var window = await Open();
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        var apply = Find<Button>("MaterialLibraryApplyPhysics");
        if (!apply.IsEnabled || Find<CheckBox>("MaterialLibraryPhysics").IsChecked != true ||
            Find<NumericUpDown>("MaterialLibraryDensity").Value != 0.7m) throw new Exception("Physical fields not loaded");
        Find<NumericUpDown>("MaterialLibraryDensity").Value = 3.25m;
        Find<NumericUpDown>("MaterialLibraryFriction").Value = 0.75m;
        Find<NumericUpDown>("MaterialLibraryBounce").Value = 0.4m;
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await task;
        var expected = originalShape with { Density = 3.25, Friction = 0.75, Bounce = 0.4 };
        var changed = _currentScene!.Entities.Single();
        if (SceneBox2D.Read(changed) != expected || SceneMaterials.Read(changed) != visual.Id ||
            SceneSpritePresentation.Read(changed) != SceneSpritePresentation.Read(entity) ||
            _currentProject!.Materials.Single(m => m.Id == preset.Id).Physics != new ForgeMaterialPhysics(3.25, 0.75, 0.4) ||
            !UndoMenu.IsEnabled) throw new Exception("Physics preset changed unrelated fields or not saved");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || SceneBox2D.Read(_currentScene!.Entities.Single()) != originalShape)
            throw new Exception("Physics material was not one scene undo");
        MoveHistory(true);
        if (!await SaveCurrentAsync()) throw new Exception("Physics preset save");
        var persisted = await _projectService.OpenAsync(project.ProjectFilePath);
        var reloaded = await _projectService.LoadMainSceneAsync(persisted);
        if (SceneBox2D.Read(reloaded.Entities.Single()) != expected || persisted.Materials.Single(m => m.Id == preset.Id).Physics != new ForgeMaterialPhysics(3.25, 0.75, 0.4))
            throw new Exception("Physics preset persistence");
        // Library edits and visual reassignment do not become an automatic live physics link.
        var future = preset with { Physics = new(10, 1, 1) };
        var resolved = SceneMaterials.Resolve(reloaded, [visual, future]);
        if (SceneBox2D.Read(resolved.Entities.Single()) != expected) throw new Exception("Library applied physics implicitly");
        _fixedObjects.Add(entity.Id); RefreshHierarchy(entity.Id);
        var lockedTask = EditMaterialsAsync(preset.Id); window = await Open();
        if (Find<Button>("MaterialLibraryApplyPhysics").IsEnabled) throw new Exception("Locked body offered physics application");
        Find<Button>("MaterialLibraryCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await lockedTask;
        _fixedObjects.Remove(entity.Id);
        var staticEntity = SceneBox2D.Write(entity, new SceneBox2D(30, 40));
        foreach (var target in new[] { staticEntity, entity with { Components = entity.Components.Where(c => c.TypeId != SceneBox2D.TypeId).ToArray() } })
        {
            bool rejected = false;
            try { _ = SceneMaterials.ApplyPhysics(target, preset); } catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Physics preset created or converted a collider");
        }
        foreach (var invalid in new[] { new ForgeMaterialPhysics(0, 0.4, 0), new ForgeMaterialPhysics(1, double.NaN, 0), new ForgeMaterialPhysics(1, 0.4, 1.1) })
        {
            bool rejected = false;
            try { SceneMaterials.Validate([preset with { Physics = invalid }]); } catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Invalid physics preset accepted");
        }
        if (JsonSerializer.Serialize(visual).Contains("Physics", StringComparison.Ordinal)) throw new Exception("Legacy material emitted null physics");
    }

    /// <summary>Verify mixed group material presets, preview, locks, no-op history and persistent physical values.</summary>
    private async Task VerifyGroupMaterialPhysicsAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Group physics presets");
        var visual = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Visual", Tint = "#82CFE8", Opacity = 45 };
        var preset = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Physical", Tint = "#C58B55", Physics = new(3.25, 0.75, 0.4) };
        project = project with { Materials = [visual, preset] };
        await _projectService.SaveAsync(project); await ShowProjectAsync(project);
        var pose = new ForgeTransform2D(10, 20, 45, 1, 1);
        var dynamicA = new SceneBox2D(30, 40, OffsetX: 2, Layer: 3, CollidesWith: 7, Dynamic: true, Density: 2, Gravity: 2);
        var dynamicB = dynamicA with { Width = 45, FixedRotation = true, InitialVelocityX = 12 };
        SceneBox2D?[] shapes = [dynamicA, dynamicB, new SceneBox2D(30, 40), new SceneBox2D(30, 40, IsTrigger: true), null, dynamicB];
        var entities = shapes.Select((shape, index) => SceneBox2D.Write(SceneMaterials.Assign(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Body " + index }, pose), visual), shape)).ToArray();
        var group = entities.Take(5).Select(e => e.Id).ToArray();
        _currentScene = _currentScene! with { Entities = entities };
        RefreshHierarchy(selectionIds: group);
        if (!await SaveCurrentAsync()) throw new Exception("Group material physics save");
        ResetHistory(); RefreshHierarchy(selectionIds: group);
        var baseline = _currentScene!;
        var originals = baseline.Entities.ToArray();
        async Task<GroupMaterialsWindow> Open()
        {
            GroupMaterialsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<GroupMaterialsWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Group material window unavailable");
        }
        T Find<T>(GroupMaterialsWindow w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Apply(GroupMaterialsWindow w)
        {
            var list = Find<ListBox>(w, "GroupMaterialsList");
            var button = Find<Button>(w, "GroupMaterialsPhysics");
            if (button.IsEnabled) throw new Exception("Non-physical selection enabled physics");
            list.SelectedItem = list.Items.Cast<object>().Single(x => x.ToString() == preset.Name);
            if (!button.IsEnabled || !Find<TextBlock>(w, "GroupMaterialsSummary").Text!.Contains(
                EditorLocalization.Format("GroupMaterialsPhysicsPreview", 3.25, 0.75, 0.4, 2, 3)))
                throw new Exception("Group physics applicability preview");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100 && (w.IsVisible || _confirming); i++) await Task.Delay(20);
        }
        await Apply(await Open());
        var changed = _currentScene!;
        for (int i = 0; i < originals.Length; i++)
        {
            var e = changed.Entities[i];
            if (i < 2)
            {
                if (SceneBox2D.Read(e) != (shapes[i]!.Value with { Density = 3.25, Friction = 0.75, Bounce = 0.4 }) ||
                    SceneMaterials.Read(e) != visual.Id || SceneSpritePresentation.Read(e) != SceneSpritePresentation.Read(originals[i]) ||
                    ForgeSceneTransform2D.Read(e) != pose) throw new Exception("Group material physics changed unrelated fields");
            }
            else if (!ReferenceEquals(e, originals[i])) throw new Exception("Ineligible or unselected object changed");
        }
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Group preset undo");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group preset redo");
        await Apply(await Open());
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group material physics no-op");
        RefreshHierarchy(group[0]); OnViewStateClick(LockButton, new RoutedEventArgs()); RefreshHierarchy(selectionIds: group);
        if (GroupMaterialsButton.IsEnabled) throw new Exception("Locked group material physics");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        RefreshHierarchy(selectionIds: group.Skip(2).ToArray());
        var staticWindow = await Open();
        var staticList = Find<ListBox>(staticWindow, "GroupMaterialsList");
        staticList.SelectedItem = staticList.Items.Cast<object>().Single(x => x.ToString() == preset.Name);
        if (Find<Button>(staticWindow, "GroupMaterialsPhysics").IsEnabled) throw new Exception("Static-only group offered physics");
        Find<Button>(staticWindow, "GroupMaterialsCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (int i = 0; i < 100 && _confirming; i++) await Task.Delay(20);
        if (!await SaveCurrentAsync()) throw new Exception("Group applied preset save");
        await ShowProjectAsync(project);
        if (SceneBox2D.Read(_currentScene!.Entities[0]) != SceneBox2D.Read(changed.Entities[0]) ||
            SceneBox2D.Read(_currentScene.Entities[1]) != SceneBox2D.Read(changed.Entities[1]) ||
            !_currentProject!.Materials.SequenceEqual(project.Materials)) throw new Exception("Group material physics persistence");
    }

    /// <summary>Verify material WAV authoring, graph target, audit, duplication and referenced-only standalone export.</summary>
    private async Task VerifyMaterialSurfaceAudioAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Material sound");
        var wood = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Wood", Tint = "#C58B55" };
        var silent = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Silent" };
        const string clip = "Assets/Audio/wood.wav";
        const string unusedClip = "Assets/Audio/unused.wav";
        var unused = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Unused", Sound = new(unusedClip, 40) };
        project = project with { Materials = [wood, silent, unused] };
        await _projectService.SaveAsync(project); await ShowProjectAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string folder = ProjectAudioAssets.AudioDirectory(directory, true)!;
        // A silence-only PCM16 fixture exercises actual parsing and copying without any audible music or effects.
        byte[] wave = new byte[48];
        "RIFF"u8.CopyTo(wave);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4), 40);
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(16), 16);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(22), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(24), 8000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(28), 16000);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(32), 2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(34), 16);
        "data"u8.CopyTo(wave.AsSpan(36));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(40), 4);
        File.WriteAllBytes(Path.Combine(folder, "wood.wav"), wave);
        File.WriteAllBytes(Path.Combine(folder, "unused.wav"), wave);
        File.WriteAllBytes(Path.Combine(folder, "broken.wav"), [1, 2, 3]);
        var actor = SceneMaterials.Assign(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Wood surface" }, wood);
        var other = SceneMaterials.Assign(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Silent surface" }, silent);
        var disabled = SceneMaterials.Assign(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Disabled", Enabled = false }, wood);
        _currentScene = _currentScene! with { Entities = [actor, other, disabled] };
        RefreshHierarchy(actor.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Surface sound scene fixture");
        ResetHistory(); RefreshHierarchy(actor.Id);
        var baseline = _currentScene;
        async Task<MaterialLibraryWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<MaterialLibraryWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Surface sound material library not open");
        }
        var task = EditMaterialsAsync(wood.Id); var window = await Open();
        T Find<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        var choice = Find<ComboBox>(window, "MaterialLibrarySound");
        var play = Find<Button>(window, "MaterialLibrarySoundPlay");
        var stop = Find<Button>(window, "MaterialLibrarySoundStop");
        var previewStatus = Find<TextBlock>(window, "MaterialLibrarySoundStatus");
        if (choice.Items.Count != 3 || Find<NumericUpDown>(window, "MaterialLibrarySoundVolume").IsEnabled ||
            play.IsEnabled || stop.IsEnabled)
            throw new Exception("Sound selector includes broken WAV or wrong no-sound state");
        choice.SelectedItem = choice.Items.Cast<object>().Single(x => x.ToString() == "wood.wav");
        var gain = Find<NumericUpDown>(window, "MaterialLibrarySoundVolume");
        if (!gain.IsEnabled) throw new Exception("Sound volume unavailable");
        gain.Value = 65;
        if (!play.IsEnabled || stop.IsEnabled) throw new Exception("Material preview should be explicit");
        // A catalog entry can disappear between selection and playback; report the actual read error without persisting the draft.
        File.Delete(Path.Combine(folder, "wood.wav"));
        try
        {
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100 && !play.IsEnabled; i++) await Task.Delay(20);
            if (!play.IsEnabled || stop.IsEnabled || string.IsNullOrWhiteSpace(previewStatus.Text) ||
                _currentProject!.Materials.Single(m => m.Id == wood.Id).Sound is not null)
                throw new Exception("Material preview read error or unexpected persistence");
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100 && !play.IsEnabled; i++) await Task.Delay(20);
            if (!play.IsEnabled || stop.IsEnabled || !string.IsNullOrEmpty(previewStatus.Text))
                throw new Exception("Cancelled material preview leaked a result");
        }
        finally { File.WriteAllBytes(Path.Combine(folder, "wood.wav"), wave); }
        Find<Button>(window, "MaterialLibrarySave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await task;
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled ||
            _currentProject!.Materials.Single(m => m.Id == wood.Id).Sound != new ForgeMaterialSound(clip, 65))
            throw new Exception("Material sound save altered scene or lost authored values");
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var draft = new SceneGraphDraft(MessageGraph("Surface audio"), [], sceneEntities: ProjectService.GraphEntities(scene));
        var soundNode = draft.AddNode(GraphNodeTypes.PlayMaterialAudio, 240, 80);
        draft.SetProperties(soundNode, "", actor.Id, 0);
        draft.Connect(draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id, "out", soundNode);
        draft.Connect(soundNode, "out", draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id);
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        var commands = graph.Compiled.Instantiate().Start().Commands;
        var voices = SceneMaterials.AudioVoices(scene.Entities, project.Materials, graph.Compiled);
        if (commands.Single().Kind != GraphGameCommandKind.PlayMaterialAudio || commands.Single().EntityId != actor.Id ||
            voices.Count != 1 || voices[actor.Id] != new SceneMaterialVoice(clip, 65))
            throw new Exception("Material sound graph route");
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            Button Action(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            Find<TextBox>(dialog, "FindGraphNodeText").Text = soundNode.ToString("D"); await Task.Delay(100);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var target = Find<ComboBox>(dialog, "MaterialAudioTargetInput");
            if (target.Items.Count != 2 || !target.SelectedItem!.ToString()!.Contains("wood.wav"))
                throw new Exception("Material audio graph selector");
            target.SelectedItem = target.Items.Cast<object>().Single(x => x.ToString()!.Contains(other.Name));
            Action("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (!Find<ComboBox>(dialog, "MaterialAudioTargetInput").SelectedItem!.ToString()!.Contains(other.Name))
                throw new Exception("Material audio graph apply");
            Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (!Find<ComboBox>(dialog, "MaterialAudioTargetInput").SelectedItem!.ToString()!.Contains(actor.Name))
                throw new Exception("Material audio graph undo");
        }
        finally { dialog.Close(false); await opened; }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Cancelled material audio inspector wrote graph");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Surface copy");
        var copyGraph = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedActor = copy.Entities.Single(e => e.Name == actor.Name);
        if (copiedActor.Id == actor.Id || copyGraph is null ||
            !copyGraph.Compiled.MaterialAudioTargets.SequenceEqual([copiedActor.Id]) ||
            SceneMaterials.AudioVoices(copy.Entities, project.Materials, copyGraph.Compiled)[copiedActor.Id].AssetPath != clip)
            throw new Exception("Material audio scene copy remapping");

        var audit = await _projectService.InspectAudioAssetsAsync(project);
        if (audit.Single(r => r.AssetPath == clip).Status != AssetAuditStatus.Used ||
            !audit.Single(r => r.AssetPath == clip).References.Single().Contains(wood.Id.ToString("D")) ||
            audit.Single(r => r.AssetPath == unusedClip).Status != AssetAuditStatus.Used)
            throw new Exception("Material sound WAV audit");
        File.Delete(Path.Combine(folder, "wood.wav"));
        try
        {
            var missing = await _projectService.InspectAudioAssetsAsync(project);
            if (missing.Single(r => r.AssetPath == clip).Status != AssetAuditStatus.MissingOrUnsafe)
                throw new Exception("Missing material WAV not audited");
            try { _ = await ProjectService.LoadSceneGraphAsync(project, scene); throw new Exception("Missing required material WAV accepted"); }
            catch (InvalidDataException) { }
            var missingTask = EditMaterialsAsync(wood.Id); window = await Open();
            if (!(Find<ComboBox>(window, "MaterialLibrarySound").SelectedItem?.ToString()?.Contains(clip) ?? false) ||
                Find<Button>(window, "MaterialLibrarySoundPlay").IsEnabled)
                throw new Exception("Missing material sound lost in library or enabled for playback");
            Find<Button>(window, "MaterialLibraryCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await missingTask;
        }
        finally { File.WriteAllBytes(Path.Combine(folder, "wood.wav"), wave); }
        var noSound = project.Materials.Select(m => m.Id == wood.Id ? m with { Sound = null } : m).ToArray();
        if (SceneMaterials.AudioVoices(scene.Entities, noSound, graph.Compiled).Count != 0)
            throw new Exception("Material without sound did not resolve to silence");
        string runtime = Path.Combine(root.FullName, "surface-runtime");
        Directory.CreateDirectory(Path.Combine(runtime, "Engine")); Directory.CreateDirectory(Path.Combine(runtime, "Editor"));
        foreach (var file in new[] { "Project Forge.exe", "Engine/forge_abi.dll", "Editor/ProjectForge.Editor.exe" })
            File.WriteAllText(Path.Combine(runtime, file), "fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine/runtime-files.txt"), "ProjectForge.Editor.exe");
        string export = Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime, runtime, project, scene))!;
        string data = Path.Combine(export, "Data");
        if (!File.ReadAllBytes(Path.Combine(data, clip)).SequenceEqual(wave) || File.Exists(Path.Combine(data, unusedClip)))
            throw new Exception("Material audio export did not select only graph targets");
        var exportedProject = await _projectService.OpenAsync(Path.Combine(data, "Project.forgeproj"));
        if (exportedProject.Materials.Single(m => m.Id == unused.Id).Sound is not null ||
            exportedProject.Materials.Single(m => m.Id == wood.Id).Sound != new ForgeMaterialSound(clip, 65) ||
            project.Materials.Single(m => m.Id == unused.Id).Sound?.AssetPath != unusedClip)
            throw new Exception("Runtime manifest retained an unexported sound or modified authoring project");
        using (var runtimeService = EngineRuntimeService.StartScene(directory, scene.Entities, null, 100, SceneMovementKeys.Default,
            graph: graph.Compiled, materials: project.Materials))
            if (runtimeService.CaptureSnapshot().Count == 0) throw new Exception("Material audio graph stopped preview");
        var game = RuntimePreviewWindow.OpenGame(Path.Combine(data, "Project.forgeproj"));
        try { game.Show(); await Task.Delay(100); }
        finally { game.Close(); }
    }

    /// <summary>Inspection is read-only, overlays the active scene, and isolates broken files from healthy scenes.</summary>
    private async Task VerifyProjectInspectionAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Аудит проекта", Path.GetFullPath("samples/Adventure"));
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var clean = await _projectService.InspectProjectAsync(project);
        if (clean.Scenes.Count < 2 || clean.IssueCount != 0 || !clean.Scenes.Any(row => row.GraphNodes > 0))
            throw new Exception("Clean Adventure overview");
        var badScene = await _projectService.CreateSceneAsync(project, "Broken scene");
        await File.WriteAllTextAsync(badScene.SceneFilePath, "{invalid");
        var graphFile = Path.Combine(directory, ProjectService.SceneGraphRelative(scene.SceneId));
        var graph = GraphJson.Parse(await File.ReadAllBytesAsync(graphFile));
        var badGraph = graph with { Nodes = graph.Nodes.Select((node, index) => index == 0 ? node with { NodeTypeId = "unknown" } : node).ToArray() };
        await File.WriteAllBytesAsync(graphFile, GraphJson.Serialize(badGraph));
        var entity = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Missing fixture", Enabled = false }, "Assets/Sprites/missing.png");
        var active = scene with { Entities = scene.Entities.Append(entity).ToArray() };
        string orphan = ProjectService.SceneGraphRelative(Guid.NewGuid());
        await File.WriteAllTextAsync(Path.Combine(directory, orphan), "Unknown graph does not need to be parsed");
        await File.WriteAllTextAsync(Path.Combine(directory, "Prefabs", "Broken.forgePrefab"), "{broken");
        string missingPrefab = await _projectService.CreatePrefabAsync(project, "Missing prefab", entity);
        var before = Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var report = await _projectService.InspectProjectAsync(project, active);
        var activeRow = report.Scenes.Single(row => row.Active);
        if (report.Scenes.Count != clean.Scenes.Count || activeRow.Id != scene.SceneId || activeRow.Entities != scene.Entities.Length + 1 ||
            activeRow.Enabled != scene.Entities.Count(e => e.Enabled) || activeRow.GraphNodes != graph.Nodes.Length ||
            !report.Issues.Any(issue => issue.Code == "PI_SCENE_INVALID" && issue.Location.EndsWith(Path.GetFileName(badScene.SceneFilePath))) ||
            !report.Issues.Any(issue => issue.Code == "GRAPH_NODE_TYPE" && issue.Location.Contains(graph.Nodes[0].Id.ToString())) ||
            !report.Issues.Any(issue => issue.Code == "PI_SPRITE_MISSING" && issue.Location.Contains(entity.Id.ToString())) ||
            !report.Issues.Any(issue => issue.Code == "PI_GRAPH_OWNER_UNKNOWN" && issue.Location == orphan) ||
            !report.Issues.Any(issue => issue.Code == "PI_PREFAB_INVALID" && issue.Location == "Prefabs/Broken.forgePrefab") ||
            !report.Issues.Any(issue => issue.Code == "PI_SPRITE_MISSING" && issue.Location.Contains(missingPrefab)) ||
            report.Prefabs != clean.Prefabs + 1 ||
            ProjectInspectionWindow.Format(report).Contains(directory, StringComparison.OrdinalIgnoreCase) ||
            before.Count != Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Length ||
            before.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Inspection diagnostics, scope or mutation");
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        try { await _projectService.InspectProjectAsync(project, active, cancel.Token); throw new Exception("Cancelled inspection ran"); }
        catch (OperationCanceledException) { }
        var dialog = new ProjectInspectionWindow(_ => Task.FromResult(report));
        dialog.Show(this);
        for (int attempt = 0; attempt < 30 && ((dialog.Content as DockPanel)?.Children.OfType<TextBox>().Single().Text?.Contains("PI_SPRITE_MISSING") != true); attempt++)
            await Task.Delay(20);
        if ((dialog.Content as DockPanel)?.Children.OfType<TextBox>().Single().Text?.Contains("PI_SPRITE_MISSING") != true)
            throw new Exception("Inspection dialog did not display count and diagnostics");
        dialog.Close();
    }

    /// <summary>Graph animation commands operate on the live native Sprite2D cursor without editing the saved scene.</summary>
    private async Task VerifyAnimationGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Граф анимации", Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.CreateSceneAsync(project, "Animation control");
        string path = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first = "Assets/Sprites/robot-01.png", second = "Assets/Sprites/robot-02.png";
        var entity = new SceneSpriteAnimation([first, second], 60, true).Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Actor" });
        scene = scene with { Entities = [entity] };
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Animation", [], sceneEntities: ProjectService.GraphEntities(scene), sceneAnimations: ProjectService.GraphAnimations(scene));
        Guid start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        Guid message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var pause = draft.AddNode(GraphNodeTypes.ControlAnimation, 200, 80);
        draft.SetProperties(pause, "pause", entity.Id, 0);
        draft.Connect(start, "out", pause); draft.Connect(pause, "out", message);
        foreach (var (ticks, action) in new[] { (2, "resume"), (4, "restart"), (5, "pause") })
        {
            Guid timer = draft.AddNode(GraphNodeTypes.Timer, 0, 100 + ticks * 50);
            draft.SetProperties(timer, "", null, ticks, repeat: false);
            Guid command = draft.AddNode(GraphNodeTypes.ControlAnimation, 200, 100 + ticks * 50);
            draft.SetProperties(command, action, entity.Id, 0);
            draft.Connect(timer, "out", command); draft.Connect(command, "out", end);
        }
        try { draft.SetProperties(pause, "resume", Guid.NewGuid(), 0); throw new Exception("Unknown animation accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphAnimationInvalid")) { }
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        var original = File.ReadAllBytes(scene.SceneFilePath);
        using (var world = EngineRuntimeService.StartScene(path, scene.Entities, null, 1, SceneMovementKeys.Default, graph: asset.Compiled))
        {
            world.SetPaused(true);
            foreach (string expected in new[] { first, first, first, second, first, second, second, second })
            {
                var snapshot = world.CaptureSnapshot().Single();
                if (snapshot.SpriteAssetPath != expected || snapshot.Id != entity.Id || !snapshot.Visible)
                    throw new Exception("Animation graph fixed-tick control");
                world.Step();
            }
        }
        if (!original.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))) throw new Exception("Animation graph saved runtime pose");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Animation control copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        if (copy.Entities.Single().Id == entity.Id || copied is null ||
            copied.Document.Nodes.Where(n => n.NodeTypeId == GraphNodeTypes.ControlAnimation)
                .Any(n => SceneGraphDraft.ReadId(n, "entity_id") != copy.Entities.Single().Id))
            throw new Exception("Animation graph scene duplication");
        var noClip = scene with { Entities = [SceneSpriteAnimation.Remove(entity)] };
        try { await ProjectService.LoadSceneGraphAsync(project, noClip); throw new Exception("Animation graph accepted removed clip"); }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }
    }

    /// <summary>Drive the real player at authored, boosted and zero speed without rewriting the scene.</summary>
    private async Task VerifyPlayerSpeedGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Скорость графа");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var player = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Player" };
        scene = new ScenePlayer(player.Id, 60).Write(scene with { Entities = [player] });
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Player speed", []);
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        Guid start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        Guid message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        Guid speed = draft.AddNode(GraphNodeTypes.PlayerSpeed, 200, 80);
        draft.SetProperties(speed, "", null, 200);
        draft.Connect(start, "out", speed); draft.Connect(speed, "out", message);
        foreach (var (eventType, key, percent) in new[] {
            (GraphNodeTypes.KeyDown, "E", 0), (GraphNodeTypes.KeyUp, "E", 100), (GraphNodeTypes.KeyDown, "R", 200) })
        {
            Guid entry = draft.AddNode(eventType, 0, 180);
            draft.SetProperties(entry, key, null, 0);
            Guid modify = draft.AddNode(GraphNodeTypes.PlayerSpeed, 200, 180);
            draft.SetProperties(modify, "", null, percent);
            draft.Connect(entry, "out", modify); draft.Connect(modify, "out", end);
        }
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        byte[] source = File.ReadAllBytes(scene.SceneFilePath);
        using (var world = EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!, scene.Entities,
            player, 60, SceneMovementKeys.Default, graph: graph.Compiled))
        {
            world.SetPaused(true); world.SetPreviewFocus(true); world.SetMovementKey(3, true);
            double Position() => world.CaptureSnapshot().Single().Transform.PositionX;
            world.Step();
            if (Position() != 2 || world.ReadHudValue(new HudBinding { Source = HudValueSource.PlayerSpeedPercent }) != 200 ||
                world.ReadHudValue(new HudBinding { Source = HudValueSource.PlayerMoving }) != 1)
                throw new Exception("Graph start speed boost and HUD");
            world.SetGraphKey("E", true); world.Step();
            if (Position() != 2 || world.ReadHudValue(new HudBinding { Source = HudValueSource.PlayerSpeedPercent }) != 0 ||
                world.ReadHudValue(new HudBinding { Source = HudValueSource.PlayerMoving }) != 0)
                throw new Exception("Graph zero speed and HUD");
            world.SetGraphKey("E", false); world.Step();
            if (Position() != 3) throw new Exception("Graph authored speed restore");
            world.SetGraphKey("R", true); world.Step();
            if (Position() != 5) throw new Exception("Graph boost");
            world.SetGraphKey("R", false); world.SetGraphKey("R", true); world.Step();
            if (Position() != 7) throw new Exception("Graph modifier compounded");
        }
        if (!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            ScenePlayer.Read(await _projectService.LoadMainSceneAsync(project)).Speed != 60)
            throw new Exception("Graph speed mutated source");
    }

    /// <summary>Creates the independent contact tutorial and plays the authored graph/HUD in the real Box2D preview.</summary>
    private async Task VerifyContactExampleAsync(DirectoryInfo root)
    {
        string source = Path.GetFullPath("samples/2D-Demo");
        var sourceScene = File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"));
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Проверка лаборатории", source, contactExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var graph = await ProjectService.LoadSceneGraphAsync(project, scene) ?? throw new Exception("Contact lab missing graph");
        var player = ScenePlayer.Read(scene);
        var actor = scene.Entities.Single(e => e.Id == player.Id);
        var ground = scene.Entities.Single(e => e.Name == EditorLocalization.Get("ContactLabGround"));
        var beacon = scene.Entities.Single(e => e.Name == EditorLocalization.Get("ContactLabIndicator"));
        var sensor = scene.Entities.Single(e => e.Name == EditorLocalization.Get("ContactLabSensor"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var hud = SceneHud.Read(scene);
        if (scene.Entities.Length != 6 || SceneBox2D.Read(actor) is not { Dynamic: true, Platformer: true } ||
            SceneBox2D.Read(beacon) is not null || SceneSpritePresentation.Read(beacon)?.OpacityPercent != 25 ||
            !graph.Compiled.ContactPairs.SequenceEqual([GraphContactPair.Create(actor.Id, ground.Id), GraphContactPair.Create(sensor.Id, actor.Id, true)]) ||
            SceneBox2D.Read(sensor) is not { IsTrigger: true } || SceneSpritePresentation.Read(sensor)?.OpacityPercent != 35 ||
            hud.Texts.Count(t => t.Binding?.Source == HudValueSource.GraphInt) != 4 ||
            !sourceScene.SequenceEqual(File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"))) ||
            (File.Exists(Path.Combine(source, "Assets/Sprites/ContactLab-Panel.png")) || File.Exists(Path.Combine(source, "Assets/Sprites/ContactLab-Sensor.png"))) || !File.Exists(Path.Combine(directory, "README.md")))
            throw new Exception("Contact lab ownership or authoring");
        using (var tile = new Avalonia.Media.Imaging.Bitmap(Path.Combine(directory, "Assets/Sprites/ContactLab-Panel.png")))
            if (tile.PixelSize != new PixelSize(64, 64)) throw new Exception("Contact lab panel image");
        using (var marker = new Avalonia.Media.Imaging.Bitmap(Path.Combine(directory, "Assets/Sprites/ContactLab-Sensor.png")))
            if (marker.PixelSize != new PixelSize(64, 64)) throw new Exception("Contact lab sensor image");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        var enter = hud.Texts.Single(t => t.Text == EditorLocalization.Get("ContactLabEnter")).Binding!;
        var exit = hud.Texts.Single(t => t.Text == EditorLocalization.Get("ContactLabExit")).Binding!;
        var sensorEnter = hud.Texts.Single(t => t.Text == EditorLocalization.Get("ContactLabSensorEnter")).Binding!;
        var sensorExit = hud.Texts.Single(t => t.Text == EditorLocalization.Get("ContactLabSensorExit")).Binding!;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, actor, player.Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled, hud: hud);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100);
            world.SetPreviewFocus(true);
            preview.SetPlaybackState(true);
            int? Alpha() => world.CaptureSnapshot().Single(e => e.Id == beacon.Id).Presentation?.OpacityPercent;
            int? SensorAlpha() => world.CaptureSnapshot().Single(e => e.Id == sensor.Id).Presentation?.OpacityPercent;
            if (Alpha() != 25 || SensorAlpha() != 35 || world.ReadHudValue(enter) != 0 || world.ReadHudValue(exit) != 0 ||
                world.ReadHudValue(sensorEnter) != 0 || world.ReadHudValue(sensorExit) != 0)
                throw new Exception("Contact lab initial HUD");
            for (int tick = 0; tick < 180; tick++) world.Step();
            preview.Render(world.CaptureSnapshot());
            if (SpritePreviewGeometry.BaseSize(new PixelSize(512, 24)) is not { Width: 128, Height: 6 } ||
                SpritePreviewGeometry.BaseSize(new PixelSize(64, 64)) != new Size(64, 64))
                throw new Exception("Contact lab sprite aspect");
            if (Alpha() != 100 || world.ReadHudValue(enter) != 1 || world.ReadHudValue(exit) != 0 ||
                world.LogicStatus != EditorLocalization.Get("ContactLabOn") || SensorAlpha() != 100 ||
                world.ReadHudValue(sensorEnter) != 1 || world.ReadHudValue(sensorExit) != 0) throw new Exception("Contact lab landing");
            await Task.Delay(80);
            CaptureTestWindow(preview, "contact-tutorial");
            world.SetJumpKey(true); world.Step(); world.SetJumpKey(false);
            for (int tick = 0; tick < 12; tick++) world.Step();
            preview.Render(world.CaptureSnapshot());
            if (Alpha() != 25 || world.ReadHudValue(enter) != 1 || world.ReadHudValue(exit) != 1 ||
                world.LogicStatus != EditorLocalization.Get("ContactLabOff") || SensorAlpha() != 35 ||
                world.ReadHudValue(sensorEnter) != 1 || world.ReadHudValue(sensorExit) != 1) throw new Exception("Contact lab jump");
            for (int tick = 0; tick < 180; tick++) world.Step();
            if (Alpha() != 100 || world.ReadHudValue(enter) != 2 || world.ReadHudValue(exit) != 1 ||
                world.InspectLogic()?.Error != null || SensorAlpha() != 100 || world.ReadHudValue(sensorEnter) != 2 ||
                world.ReadHudValue(sensorExit) != 1) throw new Exception("Contact lab re-entry");
            world.SetMovementKey(3, true);
            for (int tick = 0; tick < 60; tick++) world.Step();
            world.SetMovementKey(3, false);
            if (world.ReadHudValue(enter) != 2 || world.ReadHudValue(exit) != 1 ||
                world.ReadHudValue(sensorEnter) != 2 || world.ReadHudValue(sensorExit) != 2 || SensorAlpha() != 35)
                throw new Exception("Walking out of sensor must preserve floor contact");
            world.SetMovementKey(1, true);
            for (int tick = 0; tick < 60; tick++) world.Step();
            world.SetMovementKey(1, false);
            if (world.ReadHudValue(enter) != 2 || world.ReadHudValue(exit) != 1 ||
                world.ReadHudValue(sensorEnter) != 3 || world.ReadHudValue(sensorExit) != 2 || SensorAlpha() != 100)
                throw new Exception("Walking into sensor must preserve floor contact");
            if (SceneSpritePresentation.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single(e => e.Id == beacon.Id))?.OpacityPercent != 25)
                throw new Exception("Contact lab runtime changed saved appearance");
        }
        finally { preview.Close(); }
    }

    /// <summary>Creates a separate segment tutorial and crosses the visible line with real native movement.</summary>
    private async Task VerifyRayExampleAsync(DirectoryInfo root)
    {
        string source = Path.GetFullPath("samples/2D-Demo");
        var sourceScene = File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"));
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Проверка отрезка", source, rayExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var graph = await ProjectService.LoadSceneGraphAsync(project, scene) ?? throw new Exception("Ray lab missing graph");
        var player = ScenePlayer.Read(scene);
        var actor = scene.Entities.Single(e => e.Id == player.Id);
        var line = scene.Entities.Single(e => e.Name == EditorLocalization.Get("RayLabLine"));
        var from = scene.Entities.Single(e => e.Name == EditorLocalization.Get("RayLabFrom"));
        var to = scene.Entities.Single(e => e.Name == EditorLocalization.Get("RayLabTo"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var hud = SceneHud.Read(scene);
        var binding = hud.Texts.Single(t => t.Binding is not null).Binding!;
        var ray = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.BranchRay2D);
        if (scene.Entities.Length != 8 || SceneBox2D.Read(actor) is not { Dynamic: true, Gravity: 0, Layer: 2 } ||
            SceneBox2D.Read(line) is not null || SceneBox2D.Read(from) is not null || SceneBox2D.Read(to) is not null ||
            SceneSpritePresentation.Read(line)?.OpacityPercent != 25 || binding.Source != HudValueSource.GraphInt ||
            SceneGraphDraft.ReadId(ray, "entity_id") != from.Id || SceneGraphDraft.ReadId(ray, "other_entity_id") != to.Id ||
            SceneGraphDraft.ReadValue(ray, "mask") != "2" ||
            !sourceScene.SequenceEqual(File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"))) ||
            File.Exists(Path.Combine(source, "Assets/Sprites/RayLab-Line.png")) ||
            !File.Exists(Path.Combine(directory, "README.md")))
            throw new Exception("Ray lab ownership or authored graph");
        using (var marker = new Avalonia.Media.Imaging.Bitmap(Path.Combine(directory, "Assets/Sprites/RayLab-Line.png")))
            if (marker.PixelSize != new PixelSize(64, 64)) throw new Exception("Ray lab marker");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, actor, player.Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled, hud: hud);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100);
            world.SetPreviewFocus(true); preview.SetPlaybackState(true);
            int? Alpha() => world.CaptureSnapshot().Single(e => e.Id == line.Id).Presentation?.OpacityPercent;
            if (world.ReadHudValue(binding) != 0 || Alpha() != 25) throw new Exception("Ray lab start");
            world.SetMovementKey(2, true);
            for (int tick = 0; tick < 24; tick++) world.Step();
            if (world.ReadHudValue(binding) != 1 || Alpha() != 100) throw new Exception("Ray lab crossing");
            for (int tick = 0; tick < 24; tick++) world.Step();
            if (world.ReadHudValue(binding) != 0 || Alpha() != 25) throw new Exception("Ray lab exit");
            world.SetMovementKey(2, false); world.SetMovementKey(0, true);
            for (int tick = 0; tick < 24; tick++) world.Step();
            if (world.ReadHudValue(binding) != 1 || Alpha() != 100 ||
                SceneSpritePresentation.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single(e => e.Id == line.Id))?.OpacityPercent != 25)
                throw new Exception("Ray lab return or runtime source mutation");
        }
        finally { preview.Close(); }
    }

    /// <summary>Creates a separate joint lab and verifies native motion and F8 diagnostics.</summary>
    /// <summary>Exercises the installed motion template, independent source assets, native damping and F8 overlay.</summary>
    private async Task VerifyMotionExampleAsync(DirectoryInfo root)
    {
        string source=Path.GetFullPath("samples/2D-Demo");
        var sourceScene=File.ReadAllBytes(Path.Combine(source,"Scenes/Main.forgeScene"));
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Лаборатория движений",source,motionExample:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene) ?? throw new Exception("Motion lab graph");
        var player=ScenePlayer.Read(scene);
        var robot=scene.Entities.Single(e=>e.Id==player.Id);
        var free=scene.Entities.Single(e=>SceneBox2D.Read(e) is { Dynamic:true,InitialVelocityX:80,LinearDamping:0 });
        var damped=scene.Entities.Single(e=>SceneBox2D.Read(e) is { Dynamic:true,InitialVelocityX:80,LinearDamping:3 });
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        byte[] authored=File.ReadAllBytes(scene.SceneFilePath);
        if(scene.Entities.Length!=7 || SceneHud.Read(scene).Texts.Length!=3 ||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVelocity2D)!=4 ||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.ApplyImpulse2D)!=2 ||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.BranchBodySpeed2D)!=1 ||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetAngularVelocity2D)!=4 ||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.ApplyAngularImpulse2D)!=2 ||
            !sourceScene.SequenceEqual(File.ReadAllBytes(Path.Combine(source,"Scenes/Main.forgeScene"))) ||
            File.Exists(Path.Combine(source,"Assets/Sprites/MotionLab-Panel.png")) ||
            !File.ReadAllText(Path.Combine(directory,"README.md")).Contains("F8"))
            throw new Exception("Motion lab source/template isolation");
        using(var panel=SkiaSharp.SKBitmap.Decode(Path.Combine(directory,"Assets/Sprites/MotionLab-Panel.png")))
            if(panel is null || panel.Width!=64 || panel.Height!=64) throw new Exception("Motion lab asset");
        // The condition references an enabled dynamic entity and survives graph copy remapping.
        var condition=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchBodySpeed2D);
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия движения");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy) ?? throw new Exception("Motion copy graph");
        if(SceneGraphDraft.ReadId(copyGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchBodySpeed2D),"entity_id")!=
            copy.Entities.Single(e=>e.Name==damped.Name).Id) throw new Exception("Speed condition copy remap");
        foreach(var angular in copyGraph.Document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.SetAngularVelocity2D or GraphNodeTypes.ApplyAngularImpulse2D))
            if(SceneGraphDraft.ReadId(angular,"entity_id") is not Guid angularId || !ProjectService.GraphAngularBodies(copy).Contains(angularId))
                throw new Exception("Angular graph copy remap");
        var sourceGraph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,sourceGraph);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FindGraphNodeText");
            search.Text=condition.Id.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var target=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="BodySpeedTargetInput");
            var threshold=dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="BodySpeedThresholdInput");
            if(target.Items.Count!=3 || !target.SelectedItem!.ToString()!.Contains(damped.Name) || threshold.Text!="5")
                throw new Exception("Speed inspector target/threshold");
            threshold.Text="12"; Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!dialog.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="BodySpeedThresholdInput" && t.Text=="12"))
                throw new Exception("Speed inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!dialog.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="BodySpeedThresholdInput" && t.Text=="5"))
                throw new Exception("Speed inspector undo");
            var angularNode=graph.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.SetAngularVelocity2D);
            search.Text=angularNode.Id.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var angularTarget=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="AngularTargetInput");
            var angularUnits=dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="AngularUnitsInput");
            if(angularTarget.Items.Count!=2 || angularUnits.Text!="20") throw new Exception("Angular inspector excludes locked player");
            angularUnits.Text="-15"; Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!dialog.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="AngularUnitsInput" && t.Text=="-15"))
                throw new Exception("Angular inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!dialog.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="AngularUnitsInput" && t.Text=="20"))
                throw new Exception("Angular inspector undo");
        }
        finally { dialog.Close(false); await opened; }
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")!="1")
        {
            var statics=scene.Entities.Where(e=>SceneBox2D.Read(e) is { Dynamic:false }).ToArray();
            using var off=EngineRuntimeService.StartScene(directory,statics,null,100,"WASD",graph:graph.Compiled);
            if(off.PreviewMotion(off.CaptureSnapshot()).Any()) throw new Exception("Unsupported motion diagnostics");
            off.SetPaused(true);
            for(int i=0;i<10;i++) off.Step();
            if(off.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true || off.CaptureSnapshot().Count!=statics.Length)
                throw new Exception("Unavailable speed treated as zero instead of isolated graph fault");
            return;
        }
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,robot,player.Speed,
            SceneMovementKeys.Read(scene), graph:graph.Compiled,hud:SceneHud.Read(scene));
        world.SetPaused(true);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100);
            world.SetPreviewFocus(true); preview.SetPlaybackState(true);
            var initial=world.PreviewMotion(world.CaptureSnapshot()).ToArray();
            if(initial.Length!=3 || Math.Abs(initial.Single(m=>m.Id==free.Id).Velocity.X-1.6)>.01 ||
                Math.Abs(initial.Single(m=>m.Id==damped.Id).Angular-Math.PI/3)>.01)
                throw new Exception("F8 initial live speed");
            preview.Render(world.CaptureSnapshot());
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.F8 });
            if(!preview.PhysicsVisible || preview.VisibleMotionVectors!=2) throw new Exception("F8 motion vectors missing");
            for(int i=0;i<60;i++) world.Step();
            var after=world.PreviewMotion(world.CaptureSnapshot()).ToArray();
            if(after.Single(m=>m.Id==free.Id).Velocity.X<1.5 ||
                after.Single(m=>m.Id==damped.Id).Velocity.Length>.2 ||
                Math.Abs(after.Single(m=>m.Id==damped.Id).Angular)>.2 ||
                world.CaptureSnapshot().Single(e=>e.Id==damped.Id).Presentation?.OpacityPercent!=35)
                throw new Exception("Motion lab damping not observed");
            if(!world.SetGraphKey("R",true)) throw new Exception("Motion lab R binding");
            world.Step();
            var launch=world.PreviewMotion(world.CaptureSnapshot()).ToArray();
            if(launch.Single(m=>m.Id==free.Id).Velocity.X<1.5 ||
                launch.Single(m=>m.Id==damped.Id).Velocity.X<1.4 ||
                world.LogicStatus!=EditorLocalization.Get("MotionLabRelaunched"))
                throw new Exception("Motion lab relaunch");
            if(!world.SetGraphKey("X",true)) throw new Exception("Motion lab X binding");
            world.Step();
            preview.Render(world.CaptureSnapshot());
            if(preview.VisibleMotionVectors!=0 || world.LogicStatus!=EditorLocalization.Get("MotionLabStopped"))
                throw new Exception("Motion lab stop/F8");
            if(!world.SetGraphKey("I",true)) throw new Exception("Motion lab I binding");
            world.Step();
            preview.Render(world.CaptureSnapshot());
            if(preview.VisibleMotionVectors!=2 || world.LogicStatus!=EditorLocalization.Get("MotionLabImpulse"))
                throw new Exception("Motion lab impulse/F8");
            if(!world.SetGraphKey("T",true)) throw new Exception("Motion lab spin binding");
            world.Step();
            var spun=world.PreviewMotion(world.CaptureSnapshot()).ToArray();
            if(spun.Single(m=>m.Id==free.Id).Angular<1.9 || spun.Single(m=>m.Id==damped.Id).Angular<1.8 ||
                world.LogicStatus!=EditorLocalization.Get("MotionLabSpin")) throw new Exception("Graph angular velocity");
            if(!world.SetGraphKey("G",true)) throw new Exception("Motion lab spin stop binding");
            world.Step();
            if(world.PreviewMotion(world.CaptureSnapshot()).Where(m=>m.Id==free.Id || m.Id==damped.Id).Any(m=>Math.Abs(m.Angular)>.01))
                throw new Exception("Graph angular stop");
            if(!world.SetGraphKey("H",true)) throw new Exception("Motion lab angular impulse binding");
            world.Step();
            if(world.PreviewMotion(world.CaptureSnapshot()).Where(m=>m.Id==free.Id || m.Id==damped.Id).Any(m=>m.Angular<.1) ||
                world.LogicStatus!=EditorLocalization.Get("MotionLabSpinImpulse")) throw new Exception("Graph angular impulse");
            // The visual timer reads the next committed native sample and brightens a relaunched body.
            world.SetGraphKey("R",false); world.SetGraphKey("R",true);
            for(int i=0;i<7;i++) world.Step();
            if(world.CaptureSnapshot().Single(e=>e.Id==damped.Id).Presentation?.OpacityPercent!=100)
                throw new Exception("Live body speed condition true branch");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.F8 });
            if(preview.PhysicsVisible || preview.VisibleMotionVectors!=0 || !authored.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
                throw new Exception("Motion F8 cleanup/source preservation");
        }
        finally { preview.Close(); }
    }

    private async Task VerifyJointExampleAsync(DirectoryInfo root)
    {
        string source = Path.GetFullPath("samples/2D-Demo");
        var sourceScene = File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"));
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Проверка соединений", source, jointExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var graph = await ProjectService.LoadSceneGraphAsync(project,scene) ?? throw new Exception("Joint lab graph");
        if (graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.BreakJoint2D)!=1 ||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.CreateJoint2D)!=1)
            throw new Exception("Joint lab keyboard nodes");
        var player = ScenePlayer.Read(scene);
        var robot = scene.Entities.Single(e => e.Id == player.Id);
        var rigid = scene.Entities.Single(e => SceneDistanceJoint2D.Read(e) is { Spring: false });
        var spring = scene.Entities.Single(e => SceneDistanceJoint2D.Read(e) is { Spring: true });
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        if (scene.Entities.Length != 9 || SceneBox2D.Read(robot) is not { Dynamic: true, Gravity: 0 } ||
            SceneBox2D.Read(rigid) is not { Dynamic: true, Gravity: 1 } ||
            SceneBox2D.Read(spring) is not { Dynamic: true, Gravity: 1 } ||
            SceneHud.Read(scene).Texts.Single().Text != EditorLocalization.Get("JointLabHint") ||
            !sourceScene.SequenceEqual(File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"))) ||
            File.Exists(Path.Combine(source, "Assets/Sprites/JointLab-Panel.png")) ||
            !File.ReadAllText(Path.Combine(directory, "README.md")).Contains("F8"))
            throw new Exception("Joint lab template or ownership");
        using (var panel = SkiaSharp.SKBitmap.Decode(Path.Combine(directory, "Assets/Sprites/JointLab-Panel.png")))
            if (panel is null || panel.Width != 64 || panel.Height != 64) throw new Exception("Joint lab sprite");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1")
        {
            var staticBodies = scene.Entities.Where(e => SceneBox2D.Read(e) is { Dynamic: false }).Take(2).ToArray();
            using var legacy = new EngineRuntimeService(directory, staticBodies);
            var legacyProbe = new NativeBehaviourProbe();
            legacy.AttachTrustedBehaviour(staticBodies[0].Id, legacyProbe);
            if (!legacyProbe.WorldAccess.TryGetEntity(new(staticBodies[1].Id), out var second) ||
                legacyProbe.WorldAccess.TryCreateDistanceJoint2D(new(legacyProbe.Entity,second,100), out var absent) ||
                absent.IsValid || legacyProbe.WorldAccess.TryGetDistanceJoint2D(legacyProbe.Entity,out _))
                throw new Exception("Unsupported joint creation");
            return;
        }
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, robot, player.Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled, hud: SceneHud.Read(scene));
        world.SetPaused(true);
        var probe = new NativeBehaviourProbe();
        world.AttachTrustedBehaviour(rigid.Id, probe);
        if (!probe.WorldAccess.TryGetDistanceJoint2D(probe.Entity, out var joint) || joint.Spring ||
            !probe.WorldAccess.TryGetEntity(new(spring.Id), out var springEntity) ||
            !probe.WorldAccess.TryGetDistanceJoint2D(springEntity, out var springJoint) || !springJoint.Spring ||
            joint.Target.Id.Value != SceneDistanceJoint2D.Read(rigid)!.Value.Target)
            throw new Exception("Native joint SDK");
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100);
            world.SetPreviewFocus(true); preview.SetPlaybackState(true);
            var initial = world.CaptureSnapshot();
            if (!world.TryReadDistanceJoint(spring.Id, out _, out double initialLength) ||
                !world.TryReadDistanceJoint(rigid.Id, out double rest, out _))
                throw new Exception("Joint lab native constraints");
            for (int tick = 0; tick < 120; tick++) world.Step();
            var snapshot = world.CaptureSnapshot();
            if (!world.TryReadDistanceJoint(rigid.Id, out _, out double measured) || Math.Abs(measured-rest) > 2 ||
                !world.TryReadDistanceJoint(spring.Id, out _, out double relaxed) || Math.Abs(initialLength-relaxed) < 10 ||
                snapshot.Single(e => e.Id == rigid.Id).Transform == initial.Single(e => e.Id == rigid.Id).Transform)
                throw new Exception($"Joint lab motion rigid={measured} spring initial={initialLength}");
            if (!probe.WorldAccess.TryGetDistanceJoint2D(springEntity, out var after) ||
                Math.Abs(after.CurrentLength-springJoint.CurrentLength) < 10)
                throw new Exception("Native joint SDK live length");
            var geometry = world.PreviewJoints(snapshot).ToArray();
            if (geometry.Length != 2 || geometry.Count(j => j.Spring) != 1 ||
                geometry.Any(j => Math.Abs(new Avalonia.Vector(j.End.X-j.Start.X,j.End.Y-j.Start.Y).Length-j.Length) > 1))
                throw new Exception("Joint lab live solver anchors");
            preview.Render(snapshot);
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F8 });
            if (!preview.PhysicsVisible || preview.VisibleJoints != 2) throw new Exception("Joint lab F8 diagnostics");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F8 });
            if (preview.PhysicsVisible || preview.VisibleJoints != 0) throw new Exception("Joint lab F8 cleanup");
            var api = probe.WorldAccess;
            var old = springJoint.Handle;
            var description = new ProjectForge.GameSdk.DistanceJoint2DDescription(springEntity, springJoint.Target,
                70, Spring: true, Hertz: 4, Damping: .5, CollideConnected: true);
            if (!old.IsValid || api.TryCreateDistanceJoint2D(in description, out _) ||
                !api.TryDestroyDistanceJoint2D(old) || old.IsValid || api.TryDestroyDistanceJoint2D(old) ||
                api.TryGetDistanceJoint2D(springEntity, out _) ||
                world.PreviewJoints(world.CaptureSnapshot()).Count() != 1)
                throw new Exception("Native authored joint break or duplicate");
            if (!api.TryCreateDistanceJoint2D(in description, out var replacement) || !replacement.IsValid ||
                !api.TryReadDistanceJoint2D(replacement, out var changed) ||
                Math.Abs(changed.RestLength-70) > .001 || !changed.Spring || !changed.CollideConnected ||
                changed.Target.Id != springJoint.Target.Id || api.TryDestroyDistanceJoint2D(old) ||
                !replacement.IsValid || world.PreviewJoints(world.CaptureSnapshot()).Count() != 2)
                throw new Exception("Native runtime replacement");
            var staticPair = description with { Owner = joint.Target, Target = springJoint.Target };
            if (api.TryCreateDistanceJoint2D(in staticPair, out _) ||
                api.TryCreateDistanceJoint2D(description with { Length = 0 }, out _))
                throw new Exception("Invalid native joint creation");
            for (int tick = 0; tick < 180; tick++) world.Step();
            if (!api.TryReadDistanceJoint2D(replacement, out var settled) ||
                Math.Abs(settled.CurrentLength-changed.CurrentLength) < 5 ||
                !api.TryDestroyDistanceJoint2D(replacement) || replacement.IsValid || !joint.Handle.IsValid)
                throw new Exception("Runtime solver movement or joint lifetime");
            if (!world.SetGraphKey("R",true)) throw new Exception("Restore key missing");
            world.Step();
            if (world.LogicStatus!=EditorLocalization.Get("JointLabRestored") ||
                !api.TryGetDistanceJoint2D(springEntity,out var restored) || !restored.Spring || !restored.Handle.IsValid)
                throw new Exception("Graph restore was not a real joint");
            world.SetGraphKey("R",false); world.SetGraphKey("R",true); world.Step();
            if (!api.TryGetDistanceJoint2D(springEntity,out var same) || !same.Handle.Equals(restored.Handle))
                throw new Exception("Duplicate graph create replaced current constraint");
            world.SetGraphKey("B",true); world.Step();
            if (world.LogicStatus!=EditorLocalization.Get("JointLabBroken") || restored.Handle.IsValid ||
                api.TryGetDistanceJoint2D(springEntity,out _)) throw new Exception("Graph key did not break joint");
            world.SetGraphKey("R",false); world.SetGraphKey("R",true); world.Step();
            if (!api.TryGetDistanceJoint2D(springEntity,out var recreated) || !recreated.Handle.IsValid ||
                restored.Handle.Equals(recreated.Handle)) throw new Exception("Graph key recreation lifetime");
            if (SceneDistanceJoint2D.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single(e => e.Id == spring.Id)) !=
                SceneDistanceJoint2D.Read(spring))
                throw new Exception("Runtime joint edit altered saved authoring");

        }
        finally { preview.Close(); }
    }

    /// <summary>Checks the oriented area tutorial, including actual solver overlap.</summary>
    private async Task VerifyAreaExampleAsync(DirectoryInfo root)
    {
        string source = Path.GetFullPath("samples/2D-Demo");
        var sourceScene = File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"));
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Проверка области", source, areaExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var graph = await ProjectService.LoadSceneGraphAsync(project, scene) ?? throw new Exception("Area lab missing graph");
        var player = ScenePlayer.Read(scene);
        var actor = scene.Entities.Single(e => e.Id == player.Id);
        var region = scene.Entities.Single(e => e.Name == EditorLocalization.Get("AreaLabRegion"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var hud = SceneHud.Read(scene);
        var binding = hud.Texts.Single(t => t.Binding is not null).Binding!;
        var area = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.BranchArea2D);
        var pose = ForgeSceneTransform2D.Read(region);
        if (scene.Entities.Length != 6 || SceneBox2D.Read(actor) is not { Dynamic: true, Gravity: 0, Layer: 2 } ||
            SceneBox2D.Read(region) is not null || pose.RotationDegrees != 30 || pose.ScaleX * 64 != 160 || pose.ScaleY * 64 != 56 ||
            SceneSpritePresentation.Read(region)?.OpacityPercent != 25 || binding.Source != HudValueSource.GraphInt ||
            SceneGraphDraft.ReadId(area, "entity_id") != region.Id || SceneGraphDraft.ReadValue(area, "half_width") != "80" ||
            SceneGraphDraft.ReadValue(area, "half_height") != "28" || SceneGraphDraft.ReadValue(area, "mask") != "2" ||
            !sourceScene.SequenceEqual(File.ReadAllBytes(Path.Combine(source, "Scenes/Main.forgeScene"))) ||
            File.Exists(Path.Combine(source, "Assets/Sprites/AreaLab-Region.png")) ||
            !File.Exists(Path.Combine(directory, "README.md")))
            throw new Exception("Area lab ownership or authored graph");
        using (var marker = SkiaSharp.SKBitmap.Decode(Path.Combine(directory, "Assets/Sprites/AreaLab-Region.png")))
            if (marker is null || marker.Width != 64 || marker.Height != 64 ||
                marker.GetPixel(0,0).Alpha <= marker.GetPixel(32,32).Alpha)
                throw new Exception("Area lab marker");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, actor, player.Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled, hud: hud);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100);
            world.SetPreviewFocus(true); preview.SetPlaybackState(true);
            int? Alpha() => world.CaptureSnapshot().Single(e => e.Id == region.Id).Presentation?.OpacityPercent;
            if (world.ReadHudValue(binding) != 0 || Alpha() != 25) throw new Exception("Area lab start");
            world.SetMovementKey(2, true);
            for (int tick = 0; tick < 32; tick++) world.Step();
            if (world.ReadHudValue(binding) != 1 || Alpha() != 100) throw new Exception("Area lab overlap");
            for (int tick = 0; tick < 32; tick++) world.Step();
            if (world.ReadHudValue(binding) != 0 || Alpha() != 25) throw new Exception("Area lab exit");
            world.SetMovementKey(2, false); world.SetMovementKey(0, true);
            for (int tick = 0; tick < 32; tick++) world.Step();
            if (world.ReadHudValue(binding) != 1 || Alpha() != 100 ||
                SceneSpritePresentation.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single(e => e.Id == region.Id))?.OpacityPercent != 25)
                throw new Exception("Area lab return or runtime source mutation");
        }
        finally { preview.Close(); }
    }

    /// <summary>Authors a pair, validates both UUIDs, checks inspector/undo, remaps scene copy and observes real solver edges.</summary>
    private async Task VerifyContactGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф контактов");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Create(string name, double x, double y, SceneBox2D shape) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = true },
                new ForgeTransform2D(x, y, 0, 1, 1)), shape);
        var actor = Create("Rider", 0, 0, new SceneBox2D(20, 20, Dynamic: true, FixedRotation: true, Platformer: true, JumpSpeed: 7.5));
        var floor = Create("Floor", 0, 100, new SceneBox2D(300, 20));
        var spare = Create("Spare", 500, 100, new SceneBox2D(100, 20));
        var sensor = Create("Sensor", 0, 80, new SceneBox2D(100, 4, IsTrigger: true));
        scene = scene with { Entities = [actor, floor, spare, sensor] };
        await _projectService.SaveSceneAsync(project, scene);
        var dynamicBodies = ProjectService.GraphDynamicBodies(scene);
        var solids = ProjectService.GraphSolidBodies(scene);
        if (!dynamicBodies.SetEquals([actor.Id]) || !solids.SetEquals([actor.Id, floor.Id, spare.Id]))
            throw new Exception("Contact body filters");
        var draft = SceneGraphDraft.Create("Contact", [], sceneEntities: ProjectService.GraphEntities(scene),
            dynamicBodies: dynamicBodies, solidBodies: solids);
        Guid enters = draft.AddVariable("Enters", 0), exits = draft.AddVariable("Exits", 0);
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        Guid AddEdge(string type, Guid variable, double y)
        {
            var edge = draft.AddNode(type, 20, y);
            draft.SetProperties(edge, "", actor.Id, 0, otherEntity: floor.Id);
            var add = draft.AddNode(GraphNodeTypes.AddInt, 260, y);
            draft.SetProperties(add, "", variable, 1);
            draft.Connect(edge, "out", add); draft.Connect(add, "out", end);
            return edge;
        }
        var begin = AddEdge(GraphNodeTypes.ContactEnter, enters, 250);
        AddEdge(GraphNodeTypes.ContactExit, exits, 440);
        var prior = draft.Document;
        try { draft.SetProperties(begin, "", actor.Id, 0, otherEntity: sensor.Id); throw new Exception("Sensor pair accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphContactInvalid")) { }
        try { draft.SetProperties(begin, "", actor.Id, 0, otherEntity: actor.Id); throw new Exception("Self contact accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphContactInvalid")) { }
        if (!ReferenceEquals(draft.Document, prior)) throw new Exception("Rejected contact changed the draft");
        draft.SetProperties(begin, "", actor.Id, 0, otherEntity: spare.Id);
        draft.Undo(false);
        if (!ReferenceEquals(draft.Document, prior)) throw new Exception("Contact undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, prior, null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            search.Text = begin.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var first = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactBodyInput");
            var second = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactOtherInput");
            if (first.Items.Count != 1 || second.Items.Count != 2 || !second.SelectedItem!.ToString()!.Contains(floor.Name))
                throw new Exception("Contact inspector target filters");
            second.SelectedIndex = 1;  // Spare follows floor; the selected dynamic body is excluded.
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (!dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactOtherInput").SelectedItem!.ToString()!.Contains(spare.Name))
                throw new Exception("Contact inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (!dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactOtherInput").SelectedItem!.ToString()!.Contains(floor.Name))
                throw new Exception("Contact inspector undo");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Contact dialog mutated the saved source");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Contact copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedActor = copy.Entities.Single(e => e.Name == actor.Name);
        var copiedFloor = copy.Entities.Single(e => e.Name == floor.Name);
        if (copied is null || copiedActor.Id == actor.Id || copiedFloor.Id == floor.Id ||
            !copied.Compiled.ContactPairs.SequenceEqual([GraphContactPair.Create(copiedActor.Id, copiedFloor.Id)]))
            throw new Exception("Contact copy did not remap both UUIDs");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        // A graph pair works with no controlled player; catch-up slices still observe every tick.
        using (var independent = EngineRuntimeService.StartScene(directory, scene.Entities, null, 100, "WASD", graph: asset.Compiled))
        {
            for (int batch = 0; batch < 36; batch++) independent.Update(5.0 / 60);
            if (independent.InspectLogic()?.Variables.Single(v => v.Id == enters).Value != 1 ||
                independent.InspectLogic()?.Variables.Single(v => v.Id == exits).Value != 0)
                throw new Exception("Contact begin without a player or repeated resting edge");
        }
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, actor, 100, "WASD", graph: asset.Compiled);
        int Count(Guid id) => world.InspectLogic()!.Variables.Single(v => v.Id == id).Value;
        world.SetPaused(true);
        for (int tick = 0; tick < 180; tick++) world.Step();
        if (Count(enters) != 1 || Count(exits) != 0 || world.InspectLogic()?.EventType != "GraphContactEnter" ||
            world.InspectLogic()?.OtherEntityId != GraphContactPair.Create(actor.Id, floor.Id).Second)
            throw new Exception("Contact entry or debugger pair");
        await Task.Delay(50); // A paused preview does not call UpdateWorld.
        if (Count(enters) != 1 || Count(exits) != 0) throw new Exception("Contact while paused");
        world.SetPreviewFocus(true); world.SetJumpKey(true); world.Step(); world.SetJumpKey(false);
        for (int tick = 0; tick < 8; tick++) world.Step();
        if (Count(exits) != 1 || Count(enters) != 1 || world.InspectLogic()?.EventType != "GraphContactExit")
            throw new Exception("Contact exit");
        for (int tick = 0; tick < 180; tick++) world.Step();
        if (Count(enters) != 2 || Count(exits) != 1) throw new Exception("Contact re-entry");
    }

    /// <summary>Author a segment branch, edit its filters, duplicate endpoints and query actual live geometry.</summary>
    private async Task VerifyRayGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф отрезка");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Create(string name, double x, double y, SceneBox2D? shape = null, bool enabled = true)
        {
            var entity = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = enabled },
                new ForgeTransform2D(x, y, 0, 1, 1));
            return shape is { } collider ? SceneBox2D.Write(entity, collider) : entity;
        }
        var from = Create("From", 0, 0, new SceneBox2D(8, 8));
        var to = Create("To", 100, 0);
        var solid = Create("Solid", 40, 0, new SceneBox2D(20, 20, Layer: 2));
        var sensor = Create("Sensor", 20, 0, new SceneBox2D(10, 10, Layer: 3, IsTrigger: true));
        var moving = Create("Mover", 150, 100, new SceneBox2D(20, 20, Dynamic: true));
        var disabled = Create("Disabled", 50, 0, enabled: false);
        scene = scene with { Entities = [from, to, solid, sensor, moving, disabled] };
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Ray", [], sceneEntities: ProjectService.GraphEntities(scene));
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var ray = draft.AddNode(GraphNodeTypes.BranchRay2D, 276, 250);
        var no = draft.AddNode(GraphNodeTypes.Message, 500, 300);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 40, 250);
        draft.SetProperties(ray, "", from.Id, 1, visible: false, secondaryValue: 2, otherEntity: to.Id);
        draft.SetProperties(yes, "Hit", null, 0); draft.SetProperties(no, "Miss", null, 0);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        draft.Disconnect(start, "out"); draft.Connect(start, "out", ray); draft.Connect(timer, "out", ray);
        draft.Connect(ray, "true", yes); draft.Connect(ray, "false", no); draft.Connect(no, "out", end);
        var saved = draft.Document;
        try { draft.SetProperties(ray, "", from.Id, 0, secondaryValue: 2, otherEntity: to.Id); throw new Exception("Invalid ray layer accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphRayInvalid")) { }
        try { draft.SetProperties(ray, "", from.Id, 1, secondaryValue: 2, otherEntity: disabled.Id); throw new Exception("Disabled endpoint accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphRayInvalid")) { }
        if (!ReferenceEquals(saved, draft.Document)) throw new Exception("Invalid ray changed draft");
        draft.SetProperties(ray, "", from.Id, 3, visible: true, secondaryValue: 4, otherEntity: to.Id);
        draft.Undo(false); if (!ReferenceEquals(saved, draft.Document)) throw new Exception("Ray undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, saved, null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            search.Text = ray.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var first = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "RayFromInput");
            var second = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "RayToInput");
            if (first.Items.Count != 5 || second.Items.Count != 4 ||
                !first.SelectedItem!.ToString()!.Contains("From") || !second.SelectedItem!.ToString()!.Contains("To"))
                throw new Exception("Ray inspector endpoint choices");
            TextBox Mask() => dialog.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "RayMaskInput");
            CheckBox Bit(int layer) => dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "QueryMaskBit" + layer);
            Canvas Preview() => dialog.GetVisualDescendants().OfType<Canvas>().Single(c => c.Name == "RayGeometryPreview");
            Avalonia.Controls.Shapes.Line Segment() => Preview().Children.OfType<Avalonia.Controls.Shapes.Line>().Single();
            var initial = Segment();
            if (initial.StartPoint.Y != initial.EndPoint.Y || initial.StartPoint.X >= initial.EndPoint.X)
                throw new Exception("Ray geometry preview");
            second.SelectedIndex = -1; await Task.Delay(60);
            if (Preview().Children.Count != 0) throw new Exception("Invalid endpoint preview");
            second.SelectedIndex = Enumerable.Range(0, second.Items.Count).Single(i => second.Items[i]?.ToString()?.Contains("Mover") == true);
            await Task.Delay(60);
            if (Segment().StartPoint.Y == Segment().EndPoint.Y) throw new Exception("Ray preview not updated");
            second.SelectedIndex = Enumerable.Range(0, second.Items.Count).Single(i => second.Items[i]?.ToString()?.Contains("To") == true);
            await Task.Delay(60);
            if (Bit(2).IsChecked != true || Bit(1).IsChecked == true) throw new Exception("Mask toggle initial state");
            Bit(3).IsChecked = true; await Task.Delay(60);
            if (Mask().Text != "6") throw new Exception("Mask toggle composition");
            Mask().Text = "999"; await Task.Delay(60);
            if (Bit(3).IsEnabled) throw new Exception("Invalid mask toggles enabled");
            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "QueryMaskAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (Mask().Text != "255" || Bit(8).IsChecked != true) throw new Exception("Select all mask");
            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "QueryMaskNone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (Mask().Text != "0" || Bit(8).IsChecked == true) throw new Exception("Select no layers");
            Bit(3).IsChecked = true; await Task.Delay(60);
            if (Mask().Text != "4") throw new Exception("Toggle mask from zero");
            dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "RaySensorsInput").IsChecked = true;
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Mask().Text != "4") throw new Exception("Ray inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Mask().Text != "2" || dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "RaySensorsInput").IsChecked == true)
                throw new Exception("Ray inspector undo");
            if (Bit(2).IsChecked != true || Bit(3).IsChecked == true) throw new Exception("Undo mask picker");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Ray dialog changed source");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Ray copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedRay = copied?.Document.Nodes.Single(n => n.Id == ray) ?? throw new Exception("Ray scene copy");
        if (SceneGraphDraft.ReadId(copiedRay, "entity_id") != copy.Entities.Single(e => e.Name == "From").Id ||
            SceneGraphDraft.ReadId(copiedRay, "other_entity_id") != copy.Entities.Single(e => e.Name == "To").Id ||
            SceneGraphDraft.ReadId(copiedRay, "entity_id") == from.Id) throw new Exception("Ray copied endpoints");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var noSolver = EngineRuntimeService.StartScene(directory, [from, to, solid, sensor], null, 100, "WASD", graph: asset.Compiled))
            if (noSolver.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS") != true) throw new Exception("Unavailable ray interpreted as miss");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, moving, 100, "WASD", graph: asset.Compiled);
        if (world.LogicStatus != "Hit" || world.InspectLogic()?.Trace.Any(n => n.Id == ray) != true)
            throw new Exception("Native graph ray hit");
        world.SetPaused(true);
        var target = new NativeBehaviourProbe(); world.AttachTrustedBehaviour(to.Id, target);
        var pose = target.Entity.Get<ProjectForge.GameSdk.Transform2D>();
        target.Entity.Set(pose with { X = 10 });
        world.Step();
        if (world.LogicStatus != "Miss") throw new Exception("Native graph ray did not follow live endpoint");
        target.Entity.Set(pose); world.Step();
        if (world.LogicStatus != "Hit") throw new Exception("Native graph ray missing restored hit");
        target.Entity.Set(pose with { X = 0 }); world.Step();
        if (world.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS") != true)
            throw new Exception("Coincident ray endpoints treated as a miss");
        world.Dispose();
        // Keep the same authored endpoints and change only query flags; no saved files are touched.
        foreach (bool includeSensors in new[] { false, true })
        {
            draft.SetProperties(ray, "", from.Id, 1, visible: includeSensors, secondaryValue: 4, otherEntity: to.Id);
            using var filtered = EngineRuntimeService.StartScene(directory, scene.Entities, moving, 100, "WASD", graph: draft.Compile());
            if (filtered.LogicStatus != (includeSensors ? "Hit" : "Miss"))
                throw new Exception("Native graph sensor opt-in or mask");
        }
    }

    /// <summary>Exercises the real joint dialog, persistent references, copy/delete policy and native F5 world.</summary>
    private async Task VerifyDistanceJointSceneAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Соединения");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x,double y,bool dynamic = false) => SceneBox2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = true },
                new ForgeTransform2D(x,y,0,1,1)), new SceneBox2D(20,20,Dynamic:dynamic));
        var anchor = Entity("Anchor",0,0); var mover = Entity("Mover",0,140,true); var other = Entity("Static",100,0);
        var dialog = new DistanceJointWindow(anchor,[anchor,mover,other]);
        var opened = dialog.ShowDialog<DistanceJointWindow.Result?>(this);
        DistanceJointWindow.Result? authored;
        try
        {
            await Task.Delay(150);
            var target = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "JointTarget");
            if (target.Items.Count != 1 || !target.SelectedItem!.ToString()!.Contains("Mover"))
                throw new Exception("Joint compatible target list");
            TextBox Input(string name) => dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == name);
            Button FindJointButton(string name) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            Input("JointLength").Text = "0";
            FindJointButton("JointApply").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            await Task.Delay(60);
            if (!dialog.IsVisible) throw new Exception("Invalid length accepted");
            Input("JointAnchorY").Text = "10"; Input("JointTargetY").Text = "-10";
            FindJointButton("JointUseDistance").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            if (Input("JointLength").Text != "120") throw new Exception("Anchor distance calculator");
            Input("JointLength").Text = "100";
            FindJointButton("JointApply").RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            authored = await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(null); }
        var joint = authored?.Value ?? throw new Exception("Joint dialog did not apply");
        if (joint.Target != mover.Id || joint.AnchorY != 10 || joint.TargetAnchorY != -10 || joint.Length != 100)
            throw new Exception("Joint dialog values");
        anchor = SceneDistanceJoint2D.Write(anchor,joint);
        scene = scene with { Entities = [anchor,mover,other] };
        await _projectService.SaveSceneAsync(project,scene);
        scene = await _projectService.LoadMainSceneAsync(project);
        if (SceneDistanceJoint2D.Read(scene.Entities.Single(e => e.Id == anchor.Id)) != joint)
            throw new Exception("Joint persistence");
        var copyScene = await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Joint copy");
        var copiedAnchor = copyScene.Entities.Single(e => e.Name == "Anchor");
        var copiedMover = copyScene.Entities.Single(e => e.Name == "Mover");
        if (SceneDistanceJoint2D.Read(copiedAnchor)?.Target != copiedMover.Id || copiedMover.Id == mover.Id)
            throw new Exception("Joint scene copy target");
        var group = CopyObjects([anchor,mover]);
        if (SceneDistanceJoint2D.Read(group[0])?.Target != group[1].Id ||
            SceneDistanceJoint2D.Read(CopyObjects([anchor])[0]) is not null)
            throw new Exception("Joint object copy isolation");
        if (SceneDistanceJoint2D.Read(SceneDistanceJoint2D.Prune([anchor,other])[0]) is not null ||
            SceneDistanceJoint2D.Read(SceneDistanceJoint2D.Prune([anchor,SceneBox2D.Write(mover,null)])[0]) is not null)
            throw new Exception("Joint deletion/collider cleanup");
        try { SceneDistanceJoint2D.ValidateScene([anchor,other]); throw new Exception("Dangling joint accepted"); }
        catch (InvalidDataException) { }
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var disabled = EngineRuntimeService.StartScene(directory,[anchor,mover with { Enabled = false },other],null,100,"WASD"))
            if (disabled.TryReadDistanceJoint(anchor.Id,out _,out _)) throw new Exception("Disabled joint not suspended");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1")
        {
            try { using var unavailable = EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD");
                throw new Exception("No solver accepted a physical joint"); }
            catch (NotSupportedException) { }
            return;
        }
        using var world = EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD");
        if (!world.TryReadDistanceJoint(anchor.Id,out var rest,out var length) || Math.Abs(rest-100) > .01 || Math.Abs(length-120) > .01)
            throw new Exception("Native joint initial anchors");
        world.SetPaused(true);
        for (int tick=0;tick<120;tick++) world.Step();
        if (!world.TryReadDistanceJoint(anchor.Id,out rest,out length) || Math.Abs(length-100) > 3)
            throw new Exception("Native distance joint not constraining body");
        world.Dispose();
        if (world.TryReadDistanceJoint(anchor.Id,out _,out _)) throw new Exception("Joint world disposal");
        using var separate = EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD");
        if (!separate.TryReadDistanceJoint(anchor.Id,out _,out var fresh) || Math.Abs(fresh-120) > .01)
            throw new Exception("Joint world restart");
    }

    /// <summary>Checks authored motion persistence and actual Box2D velocity/damping.</summary>
    private async Task VerifyBodyMotionAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Проверка движения тел");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var motion = new SceneBox2D(20, 20, Dynamic: true, Gravity: 0,
            InitialVelocityX: 100, InitialVelocityY: -25, InitialAngularVelocity: 90);
        ForgeSceneEntity Body(string name, double y, SceneBox2D box) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name=name, Enabled=true },
                new ForgeTransform2D(0,y,0,1,1)), box);
        var free = Body("Свободное", 0, motion);
        var damped = Body("Демпфирование", 200, motion with { LinearDamping=4, AngularDamping=4 });
        var legacy = Body("Без скорости",400,new SceneBox2D(20,20,Dynamic:true,Gravity:0));
        scene = scene with { Entities = [free,damped,legacy] };
        await _projectService.SaveSceneAsync(project,scene);
        scene = await _projectService.LoadMainSceneAsync(project);
        if (SceneBox2D.Read(scene.Entities.Single(e=>e.Id==free.Id)) != motion ||
            SceneBox2D.Read(scene.Entities.Single(e=>e.Id==damped.Id)) != (motion with { LinearDamping=4, AngularDamping=4 }) ||
            scene.Entities.Single(e=>e.Id==free.Id).Components.Single(c=>c.TypeId==SceneBox2D.TypeId).SchemaVersion != 15 ||
            scene.Entities.Single(e=>e.Id==legacy.Id).Components.Single(c=>c.TypeId==SceneBox2D.TypeId).SchemaVersion != 8)
            throw new Exception("Motion schema roundtrip");
        foreach (var invalid in new[] { motion with { LinearDamping=101 }, motion with { InitialVelocityX=double.NaN },
            motion with { FixedRotation=true }, motion with { Dynamic=false } })
        {
            try { _ = SceneBox2D.Write(free,invalid); throw new Exception("Invalid body motion accepted"); }
            catch (InvalidDataException) { }
        }
        var wall=Body("Стена",600,new SceneBox2D(20,20));
        var sensor=Body("Сенсор",800,new SceneBox2D(20,20,IsTrigger:true));
        var platform=Body("Платформа",1000,new SceneBox2D(20,20,TravelX:100));
        var locked=Body("Блокировка вращения",1200,new SceneBox2D(20,20,Dynamic:true,Gravity:0,FixedRotation:true));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1")
        {
            using var off=new EngineRuntimeService(directory,[wall]);
            var unsupported=new NativeBehaviourProbe();
            off.AttachTrustedBehaviour(wall.Id,unsupported);
            if(unsupported.WorldAccess.TrySetPhysicsVelocity2D(unsupported.Entity,1,1) ||
                unsupported.WorldAccess.TryApplyPhysicsImpulse2D(unsupported.Entity,1,1) ||
                unsupported.WorldAccess.TrySetPhysicsAngularVelocity2D(unsupported.Entity,1) ||
                unsupported.WorldAccess.TryApplyPhysicsAngularImpulse2D(unsupported.Entity,1))
                throw new Exception("Unavailable physics commands");
            return;
        }
        using var world = new EngineRuntimeService(directory,[..scene.Entities,wall,sensor,platform,locked]);
        world.SetPaused(true);
        var probe = new NativeBehaviourProbe();
        world.AttachTrustedBehaviour(free.Id,probe);
        if (!probe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var initial) ||
            Math.Abs(initial.VelocityX-2)>0.01 || Math.Abs(initial.VelocityY+0.5)>0.01 || Math.Abs(initial.AngularVelocity-Math.PI/2)>0.01)
            throw new Exception($"Initial native velocity {initial}");
        for (int tick=0;tick<60;tick++) world.Step();
        var snapshot = world.CaptureSnapshot();
        var a=snapshot.Single(e=>e.Id==free.Id).Transform;
        var b=snapshot.Single(e=>e.Id==damped.Id).Transform;
        if (Math.Abs(a.PositionX-100)>2 || Math.Abs(a.PositionY+25)>2 ||
            Math.Abs(a.RotationDegrees-90)>2 || b.PositionX is < 10 or > 40 ||
            b.RotationDegrees is < 5 or > 40 || b.PositionY is < 185 or > 200)
            throw new Exception($"Motion integration free={a}, damped={b}");
        var api=probe.WorldAccess;
        foreach(var forbidden in new[]{wall,sensor,platform})
        {
            if(!api.TryGetEntity(new(forbidden.Id),out var entity) ||
                api.TrySetPhysicsVelocity2D(entity,1,1) || api.TryApplyPhysicsImpulse2D(entity,1,1) ||
                api.TrySetPhysicsAngularVelocity2D(entity,1) || api.TryApplyPhysicsAngularImpulse2D(entity,1))
                throw new Exception("Non-dynamic motion accepted");
        }
        if (api.TrySetPhysicsVelocity2D(default,1,1) || api.TryApplyPhysicsImpulse2D(probe.Entity,float.NaN,0) ||
            api.TrySetPhysicsVelocity2D(probe.Entity,10001,0) ||
            System.Threading.Tasks.Task.Run(()=>api.TrySetPhysicsVelocity2D(probe.Entity,0,0)).GetAwaiter().GetResult())
            throw new Exception("Invalid physics command accepted");
        if (!api.TrySetPhysicsVelocity2D(probe.Entity,3,-2) ||
            !probe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var velocity) ||
            Math.Abs(velocity.VelocityX-3)>.01 || Math.Abs(velocity.VelocityY+2)>.01 ||
            !api.TryApplyPhysicsImpulse2D(probe.Entity,velocity.Mass,0) ||
            !probe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var kicked) || Math.Abs(kicked.VelocityX-4)>.01)
            throw new Exception("Native SDK velocity or impulse");
        if (!api.TryGetEntity(new(locked.Id),out var fixedBody) ||
            api.TrySetPhysicsAngularVelocity2D(fixedBody,1) || api.TryApplyPhysicsAngularImpulse2D(fixedBody,1) ||
            api.TrySetPhysicsAngularVelocity2D(default,1) || api.TryApplyPhysicsAngularImpulse2D(probe.Entity,float.NaN) ||
            api.TrySetPhysicsAngularVelocity2D(probe.Entity,10001) ||
            api.TryApplyPhysicsAngularImpulse2D(probe.Entity,10000) ||
            System.Threading.Tasks.Task.Run(()=>api.TrySetPhysicsAngularVelocity2D(probe.Entity,1)).GetAwaiter().GetResult())
            throw new Exception("Invalid angular SDK command accepted");
        // 0.4 m square: inertia mass * (width² + height²) / 12.
        var inertia = kicked.Mass * (0.4f*0.4f + 0.4f*0.4f) / 12;
        if (!api.TrySetPhysicsAngularVelocity2D(probe.Entity,-1) ||
            !probe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var angular) ||
            Math.Abs(angular.AngularVelocity+1)>.01 ||
            !api.TryApplyPhysicsAngularImpulse2D(probe.Entity,inertia*2) ||
            !probe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var spun) ||
            Math.Abs(spun.AngularVelocity-1)>.01 || Math.Abs(spun.VelocityX-kicked.VelocityX)>.01 ||
            Math.Abs(spun.VelocityY-kicked.VelocityY)>.01)
            throw new Exception("Native SDK angular commands");
        world.Step();
        if (world.CaptureSnapshot().Single(e=>e.Id==free.Id).Transform.RotationDegrees <= a.RotationDegrees ||
            !api.TrySetPhysicsAngularVelocity2D(probe.Entity,0) ||
            !probe.Entity.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out var stopped) ||
            Math.Abs(stopped.AngularVelocity)>.01)
            throw new Exception("Angular step or stop");
        var oldEntity=probe.Entity;
        world.Dispose();
        if(api.TryApplyPhysicsImpulse2D(oldEntity,1,0) || api.TrySetPhysicsVelocity2D(oldEntity,0,0) ||
            api.TrySetPhysicsAngularVelocity2D(oldEntity,1) || api.TryApplyPhysicsAngularImpulse2D(oldEntity,1))
            throw new Exception("Disposed physics command accepted");
        using var foreign=new EngineRuntimeService(directory,scene.Entities);
        var other=new NativeBehaviourProbe();
        foreign.ConfigureMovement(free,100,"WASD");
        foreign.AttachTrustedBehaviour(free.Id,other);
        if (other.WorldAccess.TrySetPhysicsVelocity2D(other.Entity,0,0) ||
            other.WorldAccess.TryApplyPhysicsImpulse2D(other.Entity,1,1) ||
            other.WorldAccess.TrySetPhysicsVelocity2D(oldEntity,0,0) ||
            other.WorldAccess.TrySetPhysicsAngularVelocity2D(other.Entity,1) ||
            other.WorldAccess.TryApplyPhysicsAngularImpulse2D(other.Entity,1) ||
            other.WorldAccess.TrySetPhysicsAngularVelocity2D(oldEntity,1))
            throw new Exception("Controlled or foreign body accepted");
    }

    /// <summary>Checks joint authoring, inspector, copy and native deferred graph break.</summary>
    private async Task VerifyJointGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф соединений");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Body(string name, double y, bool dynamic, bool sensor = false) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name=name, Enabled=true },
                new ForgeTransform2D(0,y,0,1,1)), new SceneBox2D(20,20,Dynamic:dynamic,IsTrigger:sensor));
        var support = Body("Опора",0,false);
        var owner = SceneDistanceJoint2D.Write(Body("Груз",100,true),new SceneDistanceJoint2D(support.Id,Length:50,Spring:true));
        var sensor = Body("Сенсор",200,false,true);
        scene = scene with { Entities = [support,owner,sensor] };
        await _projectService.SaveSceneAsync(project,scene);
        var draft = SceneGraphDraft.Create("Joint",[],sceneEntities:ProjectService.GraphEntities(scene),
            solidBodies:ProjectService.GraphSolidBodies(scene),dynamicBodies:ProjectService.GraphDynamicBodies(scene));
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var condition = draft.AddNode(GraphNodeTypes.BranchJointLength2D,276,250);
        var breaker = draft.AddNode(GraphNodeTypes.BreakJoint2D,520,250);
        var no = draft.AddNode(GraphNodeTypes.Message,520,410);
        var timer = draft.AddNode(GraphNodeTypes.Timer,40,250);
        draft.SetProperties(condition,"",owner.Id,90);
        draft.SetProperties(breaker,"",owner.Id,0);
        draft.SetProperties(yes,"Разрыв",null,0); draft.SetProperties(no,"Нет связи",null,0);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Disconnect(start,"out"); draft.Connect(start,"out",condition); draft.Connect(timer,"out",condition);
        draft.Connect(condition,"true",breaker); draft.Connect(breaker,"out",yes);
        draft.Connect(condition,"false",no); draft.Connect(no,"out",end);
        var restoreKey=draft.AddNode(GraphNodeTypes.KeyDown,40,520);
        draft.SetProperties(restoreKey,"R",null,0);
        var create=draft.AddNode(GraphNodeTypes.CreateJoint2D,276,520);
        draft.SetProperties(create,"",owner.Id,50,visible:true,otherEntity:support.Id,jointHertzTenths:20,jointDampingPercent:25);
        draft.Connect(restoreKey,"out",create); draft.Connect(create,"out",end);
        var saved = draft.Document;
        try { draft.SetProperties(condition,"",owner.Id,0); throw new Exception("Invalid length accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphJointInvalid")) { }
        try { draft.SetProperties(breaker,"",sensor.Id,0); throw new Exception("Sensor joint accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphJointInvalid")) { }
        try { draft.SetProperties(create,"",owner.Id,50,otherEntity:owner.Id); throw new Exception("Joint self-link accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphCreateJointInvalid")) { }
        if (!ReferenceEquals(saved,draft.Document)) throw new Exception("Invalid joint changed draft");
        draft.SetProperties(condition,"",owner.Id,110); draft.Undo(false);
        if (!ReferenceEquals(saved,draft.Document)) throw new Exception("Joint graph undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog = new GraphEditorWindow(project,scene,source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "FindGraphNodeText");
            search.Text = condition.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var selector = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="JointOwnerInput");
            var threshold = dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="JointThresholdInput");
            if (selector.Items.Count != 2 || !selector.SelectedItem!.ToString()!.Contains("Груз") || threshold.Text!="90")
                throw new Exception("Joint inspector condition");
            search.Text = breaker.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            if (dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="JointOwnerInput").Items.Count!=2 ||
                dialog.GetVisualDescendants().OfType<TextBox>().Any(c=>c.Name=="JointThresholdInput"))
                throw new Exception("Joint inspector action");
            search.Text=create.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            if(dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="JointCreateOwnerInput").Items.Count!=2 ||
                dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="JointCreateTargetInput").SelectedItem?.ToString()?.Contains("Опора")!=true ||
                dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="JointCreateHertzInput").Text!="20")
                throw new Exception("Joint create inspector");
        }
        finally { dialog.Close(false); await opened; }
        var copy = await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия соединений");
        var copyGraph = await ProjectService.LoadSceneGraphAsync(project,copy) ?? throw new Exception("Joint copy graph");
        var copiedOwner = copy.Entities.Single(e=>e.Name==owner.Name);
        if (copyGraph.Document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D)
            .Any(n=>SceneGraphDraft.ReadId(n,"entity_id")!=copiedOwner.Id) || copiedOwner.Id==owner.Id)
            throw new Exception("Joint graph copy remap");
        var copiedCreate=copyGraph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.CreateJoint2D);
        if(SceneGraphDraft.ReadId(copiedCreate,"entity_id")!=copiedOwner.Id ||
            SceneGraphDraft.ReadId(copiedCreate,"other_entity_id")!=copy.Entities.Single(e=>e.Name==support.Name).Id)
            throw new Exception("Create joint copy endpoints");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var staticOwner = SceneBox2D.Write(SceneDistanceJoint2D.Write(owner,null),new SceneBox2D(20,20));
        using(var noSolver = EngineRuntimeService.StartScene(directory,[support,staticOwner,sensor],null,100,"WASD",graph:asset.Compiled))
            if (noSolver.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)
                throw new Exception("Unavailable joint treated as absent");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")!="1") return;
        if (Environment.GetEnvironmentVariable("FORGE_TEST_LEGACY_JOINT_ABI") == "1")
        {
            using var legacy = EngineRuntimeService.StartScene(directory,[support,SceneDistanceJoint2D.Write(owner,null),sensor],
                null,100,"WASD",graph:asset.Compiled);
            if (legacy.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)
                throw new Exception("Old ABI joint query treated as absent");
            return;
        }
        using var world = EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled);
        if (world.LogicStatus!="Разрыв" || world.TryReadDistanceJoint(owner.Id,out _,out _) ||
            world.InspectLogic()?.Trace.Any(n=>n.Id==breaker)!=true)
            throw new Exception("Graph did not break actual stretched joint");
        world.SetPaused(true); world.Step();
        if (world.LogicStatus!="Нет связи" || world.InspectLogic()?.Error is not null ||
            SceneDistanceJoint2D.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single(e=>e.Id==owner.Id)) is null)
            throw new Exception("Graph broken joint state or scene mutation");
    }

    /// <summary>Authors and exercises oriented area graph queries.</summary>
    private async Task VerifyAreaGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф области");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Create(string name, double x, double y, SceneBox2D? shape = null, bool enabled = true)
        {
            var entity = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = enabled },
                new ForgeTransform2D(x, y, 0, 1, 1));
            return shape is { } collider ? SceneBox2D.Write(entity, collider) : entity;
        }
        var center = Create("Center", 0, 0);
        var solid = Create("Solid", 40, 0, new SceneBox2D(8, 8, Layer: 2));
        var sensor = Create("Sensor", 0, 0, new SceneBox2D(10, 10, Layer: 3, IsTrigger: true));
        var mover = Create("Mover", 150, 100, new SceneBox2D(20, 20, Dynamic: true));
        var disabled = Create("Disabled", 0, 0, enabled: false);
        scene = scene with { Entities = [center, solid, sensor, mover, disabled] };
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Area", [], sceneEntities: ProjectService.GraphEntities(scene));
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var area = draft.AddNode(GraphNodeTypes.BranchArea2D, 276, 250);
        var no = draft.AddNode(GraphNodeTypes.Message, 500, 300);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 40, 250);
        draft.SetProperties(area, "", center.Id, 1, visible: false, secondaryValue: 2, areaHalfWidth: 50, areaHalfHeight: 5);
        draft.SetProperties(yes, "Overlap", null, 0); draft.SetProperties(no, "Empty", null, 0);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        draft.Disconnect(start, "out"); draft.Connect(start, "out", area); draft.Connect(timer, "out", area);
        draft.Connect(area, "true", yes); draft.Connect(area, "false", no); draft.Connect(no, "out", end);
        var saved = draft.Document;
        try { draft.SetProperties(area, "", center.Id, 1, secondaryValue: 2, areaHalfWidth: 0, areaHalfHeight: 5); throw new Exception("Invalid area geometry accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphAreaInvalid")) { }
        try { draft.SetProperties(area, "", disabled.Id, 1, secondaryValue: 2, areaHalfWidth: 50, areaHalfHeight: 5); throw new Exception("Disabled center accepted"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphAreaInvalid")) { }
        if (!ReferenceEquals(saved, draft.Document)) throw new Exception("Invalid area changed draft");
        draft.SetProperties(area, "", center.Id, 3, visible: true, secondaryValue: 4, areaHalfWidth: 60, areaHalfHeight: 8);
        draft.Undo(false); if (!ReferenceEquals(saved, draft.Document)) throw new Exception("Area undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, saved, null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            search.Text = area.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var selector = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "AreaCenterInput");
            if (selector.Items.Count != 4 || !selector.SelectedItem!.ToString()!.Contains("Center"))
                throw new Exception("Area inspector center choices");
            TextBox Width() => dialog.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "AreaWidthInput");
            Canvas Preview() => dialog.GetVisualDescendants().OfType<Canvas>().Single(c => c.Name == "AreaGeometryPreview");
            Avalonia.Controls.Shapes.Polygon Footprint() => Preview().Children.OfType<Avalonia.Controls.Shapes.Polygon>().Single();
            var initial = Footprint().Points.ToArray();
            var layer8 = dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "QueryMaskBit8");
            var areaMask = dialog.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "AreaMaskInput");
            layer8.IsChecked = true; await Task.Delay(60);
            if (areaMask.Text != "130") throw new Exception("Area mask layer eight");
            layer8.IsChecked = false; await Task.Delay(60);
            if (areaMask.Text != "2") throw new Exception("Area mask reset");
            if (initial.Length != 4 || initial[0].Y != initial[1].Y || initial[0].X >= initial[1].X)
                throw new Exception("Area preview geometry");
            Width().Text = "0"; await Task.Delay(60);
            if (Preview().Children.Count != 0) throw new Exception("Invalid area geometry preview");
            Width().Text = "55"; await Task.Delay(60);
            if (Footprint().Points.SequenceEqual(initial)) throw new Exception("Area preview did not update draft geometry");
            dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "AreaSensorsInput").IsChecked = true;
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Width().Text != "55") throw new Exception("Area inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Width().Text != "50" || dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "AreaSensorsInput").IsChecked == true)
                throw new Exception("Area inspector undo");
            if (!Footprint().Points.SequenceEqual(initial)) throw new Exception("Area preview undo");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Area dialog changed source");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Area copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedArea = copied?.Document.Nodes.Single(n => n.Id == area) ?? throw new Exception("Area scene copy");
        if (SceneGraphDraft.ReadId(copiedArea, "entity_id") != copy.Entities.Single(e => e.Name == "Center").Id ||
            SceneGraphDraft.ReadId(copiedArea, "entity_id") == center.Id) throw new Exception("Area copied center");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var noSolver = EngineRuntimeService.StartScene(directory, [center, solid, sensor], null, 100, "WASD", graph: asset.Compiled))
            if (noSolver.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS") != true) throw new Exception("Unavailable area interpreted as empty");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, mover, 100, "WASD", graph: asset.Compiled);
        if (world.LogicStatus != "Overlap" || world.InspectLogic()?.Trace.Any(n => n.Id == area) != true)
            throw new Exception("Native graph area overlap");
        world.SetPaused(true);
        var target = new NativeBehaviourProbe(); world.AttachTrustedBehaviour(center.Id, target);
        var pose = target.Entity.Get<ProjectForge.GameSdk.Transform2D>();
        target.Entity.Set(pose with { RotationDegrees = 90 }); world.Step();
        if (world.LogicStatus != "Empty") throw new Exception("Native graph area ignored live rotation");
        target.Entity.Set(pose); world.Step();
        if (world.LogicStatus != "Overlap") throw new Exception("Native graph area missing restored overlap");
        target.Entity.Set(pose with { X = 100 }); world.Step();
        if (world.LogicStatus != "Empty") throw new Exception("Native graph area ignored live center");
        world.Dispose();
        foreach (bool includeSensors in new[] { false, true })
        {
            draft.SetProperties(area, "", center.Id, 1, visible: includeSensors, secondaryValue: 4, areaHalfWidth: 50, areaHalfHeight: 5);
            using var filtered = EngineRuntimeService.StartScene(directory, scene.Entities, mover, 100, "WASD", graph: draft.Compile());
            if (filtered.LogicStatus != (includeSensors ? "Overlap" : "Empty"))
                throw new Exception("Native graph area sensor opt-in or mask");
        }
    }

    /// <summary>Author, edit, duplicate and execute directed native sensor graph pairs; legacy triggers are independent.</summary>
    private async Task VerifySensorGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф сенсоров");
        var scene = await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Create(string name, double x, double y, SceneBox2D shape, bool enabled = true) =>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, Enabled = enabled },
                new ForgeTransform2D(x, y, 0, 1, 1)), shape);
        var actor = Create("Rider", 0, 0, new SceneBox2D(20, 20, Dynamic: true, FixedRotation: true, Platformer: true));
        var floor = Create("Floor", 0, 100, new SceneBox2D(300, 20));
        var sensor = Create("Sensor", 0, 80, new SceneBox2D(100, 4, IsTrigger: true));
        var spare = Create("Spare sensor", 500, 80, new SceneBox2D(100, 4, IsTrigger: true));
        var disabled = Create("Disabled sensor", 0, 80, new SceneBox2D(100, 4, IsTrigger: true), false);
        scene = scene with { Entities = [actor, floor, sensor, spare, disabled] };
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Sensor", ProjectService.GraphTriggers(scene),
            sceneEntities: ProjectService.GraphEntities(scene), dynamicBodies: ProjectService.GraphDynamicBodies(scene),
            solidBodies: ProjectService.GraphSolidBodies(scene));
        Guid enters = draft.AddVariable("Sensor enters", 0), exits = draft.AddVariable("Sensor exits", 0);
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        Guid AddEdge(string type, Guid variable, double y)
        {
            var edge = draft.AddNode(type, 20, y);
            draft.SetProperties(edge, "", sensor.Id, 0, otherEntity: actor.Id);
            var add = draft.AddNode(GraphNodeTypes.AddInt, 260, y);
            draft.SetProperties(add, "", variable, 1);
            draft.Connect(edge, "out", add); draft.Connect(add, "out", end);
            return edge;
        }
        var enter = AddEdge(GraphNodeTypes.SensorEnter, enters, 250);
        AddEdge(GraphNodeTypes.SensorExit, exits, 440);
        var prior = draft.Document;
        foreach (var bad in new[] { (floor.Id, actor.Id), (disabled.Id, actor.Id), (sensor.Id, floor.Id), (actor.Id, sensor.Id) })
        {
            try { draft.SetProperties(enter, "", bad.Item1, 0, otherEntity: bad.Item2); throw new Exception("Invalid sensor pair accepted"); }
            catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphSensorInvalid")) { }
        }
        if (!ReferenceEquals(draft.Document, prior)) throw new Exception("Rejected sensor changed draft");
        draft.SetProperties(enter, "", spare.Id, 0, otherEntity: actor.Id);
        draft.Undo(false);
        if (!ReferenceEquals(draft.Document, prior)) throw new Exception("Sensor undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, prior, null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            search.Text = enter.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var first = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactBodyInput");
            var second = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactOtherInput");
            if (first.Items.Count != 2 || second.Items.Count != 1 || !first.SelectedItem!.ToString()!.Contains(sensor.Name) ||
                !second.SelectedItem!.ToString()!.Contains(actor.Name))
                throw new Exception("Sensor inspector did not filter disabled/solid bodies");
            first.SelectedIndex = 1;
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (!dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactBodyInput").SelectedItem!.ToString()!.Contains(spare.Name))
                throw new Exception("Sensor inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (!dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ContactBodyInput").SelectedItem!.ToString()!.Contains(sensor.Name))
                throw new Exception("Sensor inspector undo");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Sensor dialog mutated saved source");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Sensor copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedActor = copy.Entities.Single(e => e.Name == actor.Name);
        var copiedSensor = copy.Entities.Single(e => e.Name == sensor.Name);
        if (copied is null || copiedActor.Id == actor.Id || copiedSensor.Id == sensor.Id ||
            !copied.Compiled.ContactPairs.SequenceEqual([GraphContactPair.Create(copiedSensor.Id, copiedActor.Id, true)]))
            throw new Exception("Sensor copy lost directed UUIDs");
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") != "1") return;
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var independent = EngineRuntimeService.StartScene(directory, scene.Entities, null, 100, "WASD", graph: asset.Compiled))
        {
            for (int batch = 0; batch < 36; batch++) independent.Update(5.0 / 60);
            if (independent.InspectLogic()?.Variables.Single(v => v.Id == enters).Value != 1 ||
                independent.InspectLogic()?.Variables.Single(v => v.Id == exits).Value != 0)
                throw new Exception("Sensor graph requires player or repeats resting edge");
        }
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, actor, 100, "WASD", graph: asset.Compiled);
        int Count(Guid id) => world.InspectLogic()!.Variables.Single(v => v.Id == id).Value;
        world.SetPaused(true);
        for (int tick = 0; tick < 180; tick++) world.Step();
        if (Count(enters) != 1 || Count(exits) != 0 || world.InspectLogic()?.EventType != "GraphSensorEnter" ||
            world.InspectLogic()?.EntityId != sensor.Id || world.InspectLogic()?.OtherEntityId != actor.Id)
            throw new Exception("Sensor graph enter or directed debugger identities");
        await Task.Delay(30); // A paused preview does not call UpdateWorld.
        if (Count(enters) != 1 || Count(exits) != 0) throw new Exception("Sensor event while paused");
        world.SetPreviewFocus(true); world.SetJumpKey(true); world.Step(); world.SetJumpKey(false);
        for (int tick = 0; tick < 12; tick++) world.Step();
        if (Count(exits) != 1 || world.InspectLogic()?.EventType != "GraphSensorExit") throw new Exception("Sensor graph exit");
        world.SetPaused(false);
        for (int batch = 0; batch < 60; batch++) world.Update(3.0 / 60);
        if (Count(enters) != 2 || Count(exits) != 1) throw new Exception("Sensor graph reentry");
    }

    /// <summary>Round-trips graph impulse authoring, validation, scene copying and real Box2D event commands.</summary>
    private async Task VerifyImpulseGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф импульса");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var body = SceneBox2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Dynamic" },
            new SceneBox2D(20, 20, Dynamic: true, Density: 2.5, Gravity: 0));
        var wall = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Wall" },
            new ForgeTransform2D(1000, 0, 0, 1, 1)), new SceneBox2D(20, 20));
        scene = scene with { Entities = [body, wall] };
        await _projectService.SaveSceneAsync(project, scene);
        var bodies = ProjectService.GraphDynamicBodies(scene);
        if (!bodies.SetEquals([body.Id])) throw new Exception("Graph dynamic body filter");
        var draft = SceneGraphDraft.Create("Impulse", [], sceneEntities: ProjectService.GraphEntities(scene), dynamicBodies: bodies);
        Guid start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        Guid message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        Guid first = draft.AddNode(GraphNodeTypes.ApplyImpulse2D, 240, 40);
        draft.SetProperties(first, "", body.Id, 10);
        draft.Connect(start, "out", first); draft.Connect(first, "out", message);
        Guid timer = draft.AddNode(GraphNodeTypes.Timer, 0, 240);
        draft.SetProperties(timer, "", null, 2, repeat: false);
        Guid second = draft.AddNode(GraphNodeTypes.ApplyImpulse2D, 240, 240);
        draft.SetProperties(second, "", body.Id, 0, secondaryValue: -20);
        draft.Connect(timer, "out", second); draft.Connect(second, "out", end);
        var velocityTimer=draft.AddNode(GraphNodeTypes.Timer,0,440);
        draft.SetProperties(velocityTimer,"",null,4,repeat:false);
        var speed=draft.AddNode(GraphNodeTypes.SetVelocity2D,240,440);
        draft.SetProperties(speed,"",body.Id,-30,secondaryValue:10);
        draft.Connect(velocityTimer,"out",speed); draft.Connect(speed,"out",end);
        var stopTimer=draft.AddNode(GraphNodeTypes.Timer,0,640);
        draft.SetProperties(stopTimer,"",null,6,repeat:false);
        var stop=draft.AddNode(GraphNodeTypes.SetVelocity2D,240,640);
        draft.SetProperties(stop,"",body.Id,0,secondaryValue:0);
        draft.Connect(stopTimer,"out",stop); draft.Connect(stop,"out",end);
        var prior = draft.Document;
        try { draft.SetProperties(second, "", wall.Id, 1); throw new Exception("Static target accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphImpulseTargetInvalid")) { }
        try { draft.SetProperties(second, "", body.Id, 0); throw new Exception("Zero impulse accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphImpulseInvalid")) { }
        try { draft.SetProperties(speed,"",body.Id,1001); throw new Exception("Invalid velocity accepted"); }
        catch(InvalidOperationException error) when(error.Message==EditorLocalization.Get("GraphVelocityInvalid")) { }
        try { draft.SetProperties(speed,"",wall.Id,0); throw new Exception("Static velocity target accepted"); }
        catch(InvalidOperationException error) when(error.Message==EditorLocalization.Get("GraphImpulseTargetInvalid")) { }
        if (!ReferenceEquals(prior, draft.Document)) throw new Exception("Rejected impulse edited graph");
        draft.SetProperties(second, "", body.Id, 5, secondaryValue: -20);
        draft.Undo(false);
        if (!ReferenceEquals(draft.Document, prior)) throw new Exception("Impulse undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, prior, null);
        var original = File.ReadAllBytes(scene.SceneFilePath);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            search.Text = second.ToString("D");
            await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var target = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ImpulseTargetInput");
            var x = dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ImpulseXInput");
            var y = dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ImpulseYInput");
            if (target.Items.Count != 1 || target.SelectedIndex != 0 || x.Text != "0" || y.Text != "-20")
                throw new Exception("Impulse inspector target or numeric values");
            x.Text = "7"; y.Text = "-30";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (!dialog.GetVisualDescendants().OfType<TextBox>().Any(t => t.Name == "ImpulseXInput" && t.Text == "7") ||
                !dialog.GetVisualDescendants().OfType<TextBox>().Any(t => t.Name == "ImpulseYInput" && t.Text == "-30"))
                throw new Exception("Impulse inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (!dialog.GetVisualDescendants().OfType<TextBox>().Any(t => t.Name == "ImpulseYInput" && t.Text == "-20"))
                throw new Exception("Impulse inspector undo");
            search.Text=stop.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            var vx=dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="VelocityXInput");
            var vy=dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="VelocityYInput");
            if(vx.Text!="0" || vy.Text!="0" || dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="VelocityTargetInput").Items.Count!=1)
                throw new Exception("Velocity inspector zero-stop");
            vx.Text="-70"; vy.Text="20";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!dialog.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="VelocityXInput" && t.Text=="-70"))
                throw new Exception("Velocity inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!dialog.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="VelocityXInput" && t.Text=="0"))
                throw new Exception("Velocity inspector undo");
            dialog.Close(false);
            await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Closed impulse inspector changed saved graph");
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Impulse copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedBody = copy.Entities.Single(e => e.Name == body.Name);
        if (copiedBody.Id == body.Id || copied is null || copied.Document.Nodes.Where(n => n.NodeTypeId is GraphNodeTypes.ApplyImpulse2D or GraphNodeTypes.SetVelocity2D)
            .Any(n => SceneGraphDraft.ReadId(n, "entity_id") != copiedBody.Id))
            throw new Exception("Impulse copy target remapping");
        var staticScene = scene with { Entities = [SceneBox2D.Write(body, new SceneBox2D(20, 20)), wall] };
        try { await ProjectService.LoadSceneGraphAsync(project, staticScene); throw new Exception("Static target compile"); }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") == "1")
        {
            using (var badWorld = EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!, staticScene.Entities,
                null, 1, SceneMovementKeys.Default, graph: asset.Compiled))
            {
                if (badWorld.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS") != true || badWorld.CaptureSnapshot().Count != 2)
                    throw new Exception("Unavailable impulse target did not isolate graph");
                badWorld.SetPaused(true);
                badWorld.Step();
            }
            using var world = EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!, scene.Entities,
                null, 1, SceneMovementKeys.Default, graph: asset.Compiled);
            var probe = new NativeBehaviourProbe();
            world.AttachTrustedBehaviour(body.Id, probe);
            ProjectForge.GameSdk.PhysicsBody2D State() => probe.Entity.Get<ProjectForge.GameSdk.PhysicsBody2D>();
            if (Math.Abs(State().VelocityX - 2.5) > .001 || State().VelocityY != 0)
                throw new Exception("Start event did not apply native impulse");
            world.SetPaused(true);
            world.Step();
            if (State().VelocityY != 0) throw new Exception("Timer impulse early");
            world.Step();
            if (Math.Abs(State().VelocityY + 5) > .001) throw new Exception("Timer impulse missing");
            world.Step();
            if (Math.Abs(State().VelocityY + 5) > .001 ||
                Math.Abs(State().VelocityX - 2.5) > .001 ||
                world.CaptureSnapshot().Single(e => e.Id == body.Id).Transform.PositionX <= 0 ||
                world.LogicStatus?.Contains("GRAPH_PHYSICS") == true)
                throw new Exception("Impulse repeated or solver position did not change");
            world.Step();
            if(Math.Abs(State().VelocityX+3)>.001 || Math.Abs(State().VelocityY-1)>.001)
                throw new Exception("Graph velocity didn't replace native linear vector");
            world.Step();
            if(Math.Abs(State().VelocityX+3)>.001 || Math.Abs(State().VelocityY-1)>.001)
                throw new Exception("Velocity timer repeated");
            world.Step();
            if(Math.Abs(State().VelocityX)>.001 || Math.Abs(State().VelocityY)>.001)
                throw new Exception("Graph stop didn't zero native velocity");
            var stopped=world.CaptureSnapshot().Single(e=>e.Id==body.Id).Transform;
            world.Step();
            if(world.CaptureSnapshot().Single(e=>e.Id==body.Id).Transform != stopped)
                throw new Exception("Body continued moving after graph stop");
        }
        if (!original.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))) throw new Exception("Impulse mutated source scene");
    }

    /// <summary>Named clips round-trip with stable IDs; only the runtime cursor changes when a graph selects them.</summary>
    private async Task VerifyAnimationLibraryAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Библиотека клипов", Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.CreateSceneAsync(project, "Clip selection");
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first = "Assets/Sprites/robot-01.png", second = "Assets/Sprites/robot-02.png",
            third = "Assets/Sprites/alternate.png", last = "Assets/Sprites/alternate2.png";
        File.Copy(Path.Combine(directory, first), Path.Combine(directory, third));
        File.Copy(Path.Combine(directory, second), Path.Combine(directory, last));
        var legacy = new SceneSpriteAnimation([first, second], 60, true).Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Actor" });
        var original = SceneAnimationLibrary.Read(legacy)!;
        Guid alternate = Guid.NewGuid();
        var library = original with { Clips = original.Clips.Append(new NamedSpriteClip(alternate, "Движение", new([third, last], 60, true))).ToArray() };
        var entity = library.Write(legacy);
        scene = scene with { Entities = [entity] };
        await _projectService.SaveSceneAsync(project, scene);
        var reloaded = await _projectService.LoadSceneAsync(project, Path.GetFileName(scene.SceneFilePath));
        var saved = SceneAnimationLibrary.Read(reloaded.Entities.Single())!;
        if (saved.DefaultId != original.DefaultId || saved.Clips.Length != 2 || saved.Find(alternate)?.Name != "Движение" ||
            SceneSpriteAnimation.EditorSprite(reloaded.Entities.Single()) != first ||
            !SceneAnimationLibrary.AllFrames(entity).SequenceEqual(new[] { first, second, third, last }))
            throw new Exception("Clip catalog persistence");
        var prefab = await _projectService.CreatePrefabAsync(project, "Clip library", entity);
        if (SceneAnimationLibrary.Read(await _projectService.InstantiatePrefabAsync(project, prefab))?.Find(alternate)?.Clip.Frames[0] != third)
            throw new Exception("Clip prefab persistence");
        if (!(await _projectService.InspectSpriteAssetsAsync(project)).Any(row => row.AssetPath == last && row.Status == AssetAuditStatus.Used))
            throw new Exception("Noninitial clip missing from audit");

        var draft = SceneGraphDraft.Create("Clips", [], sceneEntities: ProjectService.GraphEntities(scene),
            sceneAnimations: ProjectService.GraphAnimations(scene), animationClips: ProjectService.GraphAnimationClips(scene));
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        foreach (var (ticks, clip) in new[] { (2, alternate), (3, alternate), (5, original.DefaultId) })
        {
            Guid timer = draft.AddNode(GraphNodeTypes.Timer, 0, 100 + ticks * 50);
            draft.SetProperties(timer, "", null, ticks, repeat: false);
            Guid select = draft.AddNode(GraphNodeTypes.SelectAnimation, 200, 100 + ticks * 50);
            draft.SetProperties(select, "", entity.Id, 0, animationClipId: clip);
            draft.Connect(timer, "out", select); draft.Connect(select, "out", end);
        }
        var source = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default, graph: source.Compiled))
        {
            world.SetPaused(true);
            foreach (string expected in new[] { first, second, third, last, third, first, second, first })
            {
                if (world.CaptureSnapshot().Single().SpriteAssetPath != expected)
                    throw new Exception("Native clip switch or same-clip idempotence");
                world.Step();
            }
        }
        // A bound movement clip is driven by actual position changes, not a held key or render clock.
        var motionLibrary = library with { MovingId = alternate };
        var walker = ForgeSceneTransform2D.Write(motionLibrary.Write(entity), ForgeTransform2D.Default with { PositionX = 9998 });
        var motionScene = await _projectService.CreateSceneAsync(project, "Movement binding");
        await _projectService.SaveSceneAsync(project, motionScene with { Entities = [walker] });
        walker = (await _projectService.LoadSceneAsync(project, Path.GetFileName(motionScene.SceneFilePath))).Entities.Single();
        var restoredMotion = SceneAnimationLibrary.Read(walker)!;
        if (restoredMotion.MovingId != alternate || restoredMotion.DefaultId != library.DefaultId ||
            walker.Components.Single(c => c.TypeId == SceneSpriteAnimation.TypeId).SchemaVersion != 5 ||
            (restoredMotion with { MovingId = null }).Write(walker).Components.Single(c => c.TypeId == SceneSpriteAnimation.TypeId).SchemaVersion != 4)
            throw new Exception("Movement clip schema version");
        try { (motionLibrary with { MovingId = library.DefaultId }).Write(walker); throw new Exception("Same clip bound twice"); }
        catch (InvalidDataException) { }
        var events = SceneGraphDraft.Create("Movement events", []);
        Guid eventEnd = events.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        foreach (var (eventType, message) in new[] { (GraphNodeTypes.MovementStart, "Движение"), (GraphNodeTypes.MovementStop, "Покой") })
        {
            Guid entry = events.AddNode(eventType, 0, 100);
            Guid text = events.AddNode(GraphNodeTypes.Message, 200, 100);
            events.SetProperties(text, message, null, 0);
            events.Connect(entry, "out", text); events.Connect(text, "out", eventEnd);
        }
        var motionGraph = events.Compile();
        using (var world = EngineRuntimeService.StartScene(directory, [walker], walker, 60, SceneMovementKeys.Default, graph: motionGraph))
        {
            world.SetPaused(true); world.SetPreviewFocus(true);
            long startRevision = world.LogicRevision;
            string Frame() => world.CaptureSnapshot().Single().SpriteAssetPath!;
            if (Frame() != first) throw new Exception("Idle initial");
            world.SetMovementKey(3, true); world.Step();
            if (Frame() != third || world.LogicStatus != "Движение" || world.LogicRevision != startRevision + 1)
                throw new Exception("Move starts on first pose with one event");
            world.Step();
            if (Frame() != last || world.LogicRevision != startRevision + 1)
                throw new Exception("Move advances without repeat event");
            world.Step(); // Held key, but the actor is blocked by the world boundary.
            if (Frame() != first || world.LogicStatus != "Покой" || world.LogicRevision != startRevision + 2)
                throw new Exception("Boundary returns idle and fires stop");
            world.SetMovementKey(3, false); world.Step();
            if (Frame() != second || world.LogicRevision != startRevision + 2)
                throw new Exception("Idle advances without repeat event");
            world.SetMovementKey(2, true); world.Step();
            if (Frame() != third) throw new Exception("Movement resumes");
            world.SetPreviewFocus(false); world.Step();
            if (Frame() != first || world.LogicStatus != "Покой" || world.LogicRevision != startRevision + 4)
                throw new Exception("Focus loss returns idle and fires stop");
        }
        using (var world = EngineRuntimeService.StartScene(directory, [walker], walker, 60, SceneMovementKeys.Default))
        {
            world.SetPreviewFocus(true); world.SetMovementKey(3, true);
            // Three ticks reach and then hit the bound; a batched update must see the same idle edge.
            if (world.Update(3.0 / 60).StepsExecuted != 3 || world.CaptureSnapshot().Single().SpriteAssetPath != first)
                throw new Exception("Movement catch-up tick ordering");
        }
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Clip selection copy");
        var copiedGraph = await ProjectService.LoadSceneGraphAsync(project, copy);
        if (copiedGraph is null || copiedGraph.Document.Nodes.Where(n => n.NodeTypeId == GraphNodeTypes.SelectAnimation)
            .Any(n => SceneGraphDraft.ReadId(n, "entity_id") != copy.Entities.Single().Id ||
                SceneAnimationLibrary.Read(copy.Entities.Single())!.Find(SceneGraphDraft.ReadId(n, "clip_id")) is null))
            throw new Exception("Clip graph duplication");
        var withoutAlternate = scene with { Entities = [original.Write(entity)] };
        try { await ProjectService.LoadSceneGraphAsync(project, withoutAlternate); throw new Exception("Removed clip accepted"); }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }

        // Exercise the real export staging entry point with inert runtime placeholders, not an external installer.
        string runtime = Path.Combine(root.FullName, "ClipExportRuntime");
        Directory.CreateDirectory(Path.Combine(runtime, "Engine"));
        Directory.CreateDirectory(Path.Combine(runtime, "Editor"));
        File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine/forge_abi.dll"), "fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine/runtime-files.txt"), "");
        File.WriteAllText(Path.Combine(runtime, "box2d.txt"), "fixture");
        string output = Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime, root.FullName, project, scene))!;
        if (!File.Exists(Path.Combine(output, "Data", last)) || !File.Exists(Path.Combine(output, "Data", third)))
            throw new Exception("Noninitial clip assets absent from export");
    }

    /// <summary>Open the actual clip preview from the inspector, scrub precise positions, and preserve the authored scene.</summary>
    private async Task VerifyAnimationTimelineAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Animation timeline", Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string atlas = "Assets/Sprites/robot-01.png", whole = "Assets/Sprites/robot-02.png";
        var left = new TileSourceRect(0, 0, 16, 16);
        var right = new TileSourceRect(16, 0, 16, 16);
        var clip = new SceneSpriteAnimation([atlas, atlas, atlas, whole], 12, false, MotionOnly: true, PingPong: true, Reverse: true,
            Regions: [left, right, right, null]);
        var cursor = new SpriteAnimationCursor(clip);
        if (cursor.SequenceLength != 7 || !Enumerable.Range(0, 7).Select(cursor.FrameIndexAt).SequenceEqual([3, 2, 1, 0, 1, 2, 3]))
            throw new Exception("One-shot reverse ping-pong sequence mapping");
        cursor.SeekSequenceIndex(2);
        cursor.Advance(4, true);
        if (cursor.SequenceIndex != 2 || cursor.CurrentRegion != right) throw new Exception("Exact timeline seek phase");
        cursor.Advance(1, true);
        if (cursor.SequenceIndex != 3 || cursor.CurrentRegion != left) throw new Exception("Seek did not resume at a complete frame boundary");
        try { cursor.SeekSequenceIndex(7); throw new Exception("Out-of-range seek accepted"); }
        catch (ArgumentOutOfRangeException) { }
        if (cursor.SequenceIndex != 3) throw new Exception("Rejected seek changed phase");
        var loop = new SpriteAnimationCursor(clip with { Loop = true });
        if (loop.SequenceLength != 6 || !Enumerable.Range(0, 6).Select(loop.FrameIndexAt).SequenceEqual([3, 2, 1, 0, 1, 2]))
            throw new Exception("Looping reverse ping-pong sequence mapping");
        loop.SeekSequenceIndex(5); loop.Advance(5, true);
        if (loop.SequenceIndex != 0 || loop.Current != whole) throw new Exception("Seek and loop wrap");
        var single = new SpriteAnimationCursor(new SceneSpriteAnimation([whole], 12, false, PingPong: true));
        single.SeekSequenceIndex(0);
        if (single.SequenceLength != 1 || single.CurrentIndex != 0) throw new Exception("Single-frame timeline");

        var entity = clip.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Timeline actor" });
        scene = scene with { Entities = [entity] };
        await _projectService.SaveSceneAsync(project, scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(entity.Id);
        ResetHistory(); RefreshHierarchy(entity.Id);
        var baseline = _currentScene;
        byte[] sourceBefore = File.ReadAllBytes(scene.SceneFilePath);
        PreviewAnimation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AnimationPreviewWindow? preview = null;
        for (int i = 0; i < 100 && preview is null; i++)
        {
            await Task.Delay(20);
            preview = OwnedWindows.OfType<AnimationPreviewWindow>().FirstOrDefault(w => w.IsVisible);
        }
        if (preview is null) throw new Exception("Animation preview entry point did not open");
        T Find<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        try
        {
            var timeline = Find<Slider>(preview, "AnimationPreviewTimeline");
            var exact = Find<NumericUpDown>(preview, "AnimationPreviewSequenceInput");
            var previous = Find<Button>(preview, "AnimationPreviewPreviousFrame");
            var next = Find<Button>(preview, "AnimationPreviewNextFrame");
            var play = Find<Button>(preview, "AnimationPreviewPlay");
            var image = Find<Image>(preview, "AnimationPreviewImage");
            var position = Find<TextBlock>(preview, "AnimationPreviewPosition");
            if (timeline.Maximum != 6 || exact.Maximum != 7 || exact.Value != 1 || previous.IsEnabled ||
                preview.CurrentFrame != whole || preview.CurrentPosition != 0 || image.Source is null ||
                Find<Image>(preview, "AnimationPreviewThumbnailImage1").Source is not Avalonia.Media.Imaging.CroppedBitmap ||
                Find<TextBlock>(preview, "AnimationPreviewThumbnailLabel1").Text != "2 · 3")
                throw new Exception("Timeline initial state or atlas thumbnail");
            Find<Button>(preview, "AnimationPreviewThumbnail1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (preview.CurrentRegion != right || exact.Value != 2 || !previous.IsEnabled ||
                position.Text is null || !position.Text.Contains("2/7"))
                throw new Exception("Scrubbing an atlas region");
            exact.Value = 3;
            if (preview.CurrentRegion != right || preview.CurrentPosition != 2 || timeline.Value != 2 ||
                position.Text is null || !position.Text.Contains("3/7"))
                throw new Exception("Repeated image failed to update exact position");
            preview.Advance(4);
            if (preview.CurrentPosition != 2) throw new Exception("Scrub lost fractional frame phase");
            preview.Advance(1);
            if (preview.CurrentPosition != 3 || preview.CurrentRegion != left || exact.Value != 4)
                throw new Exception("Playback from seek did not advance slider");
            previous.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (preview.CurrentPosition != 2 || preview.CurrentRegion != right) throw new Exception("Previous frame");
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (preview.CurrentPosition != 3 || preview.CurrentRegion != left) throw new Exception("Next frame");
            timeline.Value = 6;
            if (next.IsEnabled || preview.CurrentFrame != whole || preview.CurrentPosition != 6)
                throw new Exception("One-shot end position");
            preview.Advance(5);
            play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (preview.CurrentPosition != 0) throw new Exception("Completed one-shot did not restart");
            timeline.Value = 4;
            await Task.Delay(120);
            if (preview.CurrentPosition != 4 || play.Content?.ToString() != EditorLocalization.Get("AnimationPreviewPlay"))
                throw new Exception("Scrubbing while playing did not pause");
            Find<Button>(preview, "AnimationPreviewReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (preview.CurrentPosition != 0 || exact.Value != 1) throw new Exception("Reset did not update timeline");
        }
        finally { preview.Close(); }
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled ||
            !sourceBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Timeline preview changed scene or undo history");

        // A missing frame is still a position; a single-frame clip has no seek range.
        var missingPreview = new AnimationPreviewWindow(directory, new SceneSpriteAnimation([whole, "Assets/Sprites/preview_missing.png"], 12, true));
        missingPreview.Show(this);
        Find<Slider>(missingPreview, "AnimationPreviewTimeline").Value = 1;
        if (Find<Image>(missingPreview, "AnimationPreviewImage").Source is not null ||
            !Find<TextBlock>(missingPreview, "AnimationPreviewFrame").Text!.Contains(EditorLocalization.Get("SpriteUnavailable")))
            throw new Exception("Missing frame timeline display");
        missingPreview.Close();
        var singlePreview = new AnimationPreviewWindow(directory, new SceneSpriteAnimation([whole], 12, false, PingPong: true));
        singlePreview.Show(this);
        if (Find<Slider>(singlePreview, "AnimationPreviewTimeline").IsEnabled ||
            Find<NumericUpDown>(singlePreview, "AnimationPreviewSequenceInput").IsEnabled ||
            Find<Button>(singlePreview, "AnimationPreviewNextFrame").IsEnabled)
            throw new Exception("Single-frame timeline controls");
        singlePreview.Close();

        // The visible page is bounded, and advancing to a new page during playback does not decode thumbnails until pause.
        var longPreview = new AnimationPreviewWindow(directory, new SceneSpriteAnimation(Enumerable.Repeat(whole, 9).ToArray(), 12, true));
        longPreview.Show(this);
        var pagePlay = Find<Button>(longPreview, "AnimationPreviewPlay");
        var pageImage = Find<Image>(longPreview, "AnimationPreviewThumbnailImage0");
        if (pageImage.Source is null) throw new Exception("Initial thumbnail page not decoded");
        pagePlay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        longPreview.Advance(35);
        if (longPreview.CurrentPosition != 7 || pageImage.Source is not null ||
            Find<TextBlock>(longPreview, "AnimationPreviewThumbnailLabel0").Text != "8 · 8" ||
            Find<Button>(longPreview, "AnimationPreviewThumbnail2").IsVisible)
            throw new Exception("Playback thumbnail page was unbounded or decoded on the timer");
        pagePlay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (pageImage.Source is null) throw new Exception("Paused thumbnail page did not decode");
        Find<Button>(longPreview, "AnimationPreviewThumbnail1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (longPreview.CurrentPosition != 8) throw new Exception("Thumbnail click selected wrong page position");
        longPreview.Close();
    }

    /// <summary>Edit an actual named clip using a private timeline draft, including atlas regions, capacity and local/scene history.</summary>
    private async Task VerifyAnimationTimelineEditAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Animation timeline edit", Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string atlas = "Assets/Sprites/robot-01.png", whole = "Assets/Sprites/robot-02.png";
        var left = new TileSourceRect(0, 0, 16, 16);
        var right = new TileSourceRect(16, 0, 16, 16);
        var idle = new SceneSpriteAnimation([whole], 60, true);
        var motion = new SceneSpriteAnimation([atlas, atlas, whole], 12, true, MotionOnly: true, PingPong: true, Reverse: true,
            Regions: [left, right, null], Holds: [3, 2, 1]);
        var actor = idle.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Clip edit actor" });
        var library = SceneAnimationLibrary.Read(actor)!;
        var motionId = Guid.NewGuid();
        library = library with { Clips = library.Clips.Append(new NamedSpriteClip(motionId, "Motion", motion)).ToArray(), MovingId = motionId };
        actor = library.Write(actor);
        scene = scene with { Entities = [actor] };
        await _projectService.SaveSceneAsync(project, scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(actor.Id);
        AnimationClipList.SelectedIndex = 1;
        AnimationFrameList.SelectedIndex = 0;
        ResetHistory(); RefreshHierarchy(actor.Id);
        AnimationClipList.SelectedIndex = 1;
        AnimationFrameList.SelectedIndex = 0;
        var baseline = _currentScene;
        byte[] sourceBefore = File.ReadAllBytes(scene.SceneFilePath);
        byte[] atlasBefore = File.ReadAllBytes(Path.Combine(directory, atlas));
        T Find<T>(Window w, string name) where T : Control => w.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task<AnimationPreviewWindow> Open()
        {
            if (!EditAnimationTimeline.IsEnabled) throw new Exception("Animation edit entry disabled");
            EditAnimationTimeline.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<AnimationPreviewWindow>().FirstOrDefault(w => w.IsVisible) is { } preview) return preview;
                await Task.Delay(20);
            }
            throw new Exception("Animation timeline editor not open");
        }
        void Click(AnimationPreviewWindow w, string name)
        {
            var button = Find<Button>(w, name);
            if (!button.IsEnabled) throw new Exception("Disabled draft action: " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void EditDraft(AnimationPreviewWindow edit)
        {
            var timeline = Find<Slider>(edit, "AnimationPreviewTimeline");
            if (edit.CurrentRegion != left || edit.CurrentPosition != 2 || Find<Button>(edit, "AnimationTimelineMoveBefore").IsEnabled ||
                Find<Button>(edit, "AnimationTimelineApply").IsEnabled)
                throw new Exception("Draft initial authored selection or empty changes");
            Click(edit, "AnimationTimelineDuplicate");
            if (edit.CurrentRegion != left || edit.CurrentPosition != 2 || timeline.Maximum != 5)
                throw new Exception("Draft duplicate or range");
            Click(edit, "AnimationTimelineMoveAfter");
            if (edit.CurrentRegion != left || edit.CurrentPosition != 1)
                throw new Exception("Draft authored move under reverse playback");
            Click(edit, "AnimationTimelineUndo");
            if (edit.CurrentRegion != left || edit.CurrentPosition != 2)
                throw new Exception("Draft undo position");
            Click(edit, "AnimationTimelineRedo");
            if (edit.CurrentRegion != left || edit.CurrentPosition != 1)
                throw new Exception("Draft redo position");
            timeline.Value = 3; // First authored frame, not the current duplicate, in reversed traversal.
            if (edit.CurrentRegion != left || edit.CurrentPosition != 3) throw new Exception("Draft seek before delete");
            Click(edit, "AnimationTimelineRemove");
            if (edit.CurrentRegion != right || edit.CurrentPosition != 2 || timeline.Maximum != 3 ||
                !Find<Button>(edit, "AnimationTimelineApply").IsEnabled || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
                throw new Exception("Draft removal or premature scene mutation");
            var hold = Find<NumericUpDown>(edit, "AnimationTimelineHold");
            if (hold.Value != 2) throw new Exception("Hold did not follow authored frame");
            hold.Value = 4;
            Click(edit, "AnimationTimelineUndo");
            if (hold.Value != 2) throw new Exception("Frame hold undo");
            Click(edit, "AnimationTimelineRedo");
            if (hold.Value != 4) throw new Exception("Frame hold redo");
            var fps = Find<NumericUpDown>(edit, "AnimationTimelineFps");
            var loop = Find<CheckBox>(edit, "AnimationTimelineLoop");
            var pingPong = Find<CheckBox>(edit, "AnimationTimelinePingPong");
            var reverse = Find<CheckBox>(edit, "AnimationTimelineReverse");
            var motionOnly = Find<CheckBox>(edit, "AnimationTimelineMotionOnly");
            fps.Value = 24;
            loop.IsChecked = false;
            if (timeline.Maximum != 4 || edit.CurrentRegion != right) throw new Exception("Draft one-shot range");
            reverse.IsChecked = false;
            if (edit.CurrentPosition != 0 || edit.CurrentRegion != right) throw new Exception("Draft reverse setting did not retain authored frame");
            pingPong.IsChecked = false;
            if (timeline.Maximum != 2 || edit.CurrentPosition != 0) throw new Exception("Draft once range");
            motionOnly.IsChecked = false;
            Click(edit, "AnimationTimelineUndo");
            if (motionOnly.IsChecked != true || fps.Value != 24 || edit.CurrentRegion != right)
                throw new Exception("Draft playback setting undo");
            Click(edit, "AnimationTimelineRedo");
            if (motionOnly.IsChecked != false || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
                throw new Exception("Draft playback setting redo or premature commit");

        }
        var editor = await Open();
        EditDraft(editor);
        Click(editor, "AnimationTimelineCancel");
        await Task.Delay(30);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled ||
            !sourceBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Cancelled timeline edit wrote scene");
        editor = await Open();
        EditDraft(editor);
        Click(editor, "AnimationTimelineApply");
        for (int i = 0; i < 100 && ReferenceEquals(baseline, _currentScene); i++) await Task.Delay(20);
        SceneAnimationLibrary Current() => SceneAnimationLibrary.Read(_currentScene!.Entities.Single())!;
        var expected = new[] { new SpriteFrameReference(atlas, right), new SpriteFrameReference(atlas, left), new SpriteFrameReference(whole) };
        if (ReferenceEquals(baseline, _currentScene) || !UndoMenu.IsEnabled || _animationClipId != motionId ||
            Current().DefaultId != library.DefaultId || Current().MovingId != motionId ||
            !Current().Default.Clip.VisualFrames.SequenceEqual(idle.VisualFrames) ||
            !Current().Find(motionId)!.Clip.VisualFrames.SequenceEqual(expected) ||
            Current().Find(motionId)!.Clip.Reverse || Current().Find(motionId)!.Clip.PingPong ||
            Current().Find(motionId)!.Clip.MotionOnly || Current().Find(motionId)!.Clip.Loop ||
            Current().Find(motionId)!.Clip.FramesPerSecond != 24 ||
            !Current().Find(motionId)!.Clip.HoldValues().SequenceEqual(new[] { 4, 3, 1 }) ||
            !sourceBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            !atlasBefore.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, atlas))))
            throw new Exception("Timeline commit lost named identity, flags, region or wrote unrelated files");
        MoveHistory(false);
        if (!Current().Find(motionId)!.Clip.VisualFrames.SequenceEqual(motion.VisualFrames))
            throw new Exception("Scene undo did not revert entire timeline draft");
        if (!Current().Find(motionId)!.Clip.SameAuthoredClip(motion)) throw new Exception("Scene undo did not revert playback settings");
        MoveHistory(true);
        if (!Current().Find(motionId)!.Clip.VisualFrames.SequenceEqual(expected)) throw new Exception("Scene redo of timeline draft");
        _fixedObjects.Add(actor.Id); RefreshHierarchy(actor.Id);
        if (EditAnimationTimeline.IsEnabled) throw new Exception("Locked clip timeline editor enabled");
        _fixedObjects.Remove(actor.Id); RefreshHierarchy(actor.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Timeline edit save");
        var loaded = await _projectService.LoadMainSceneAsync(project);
        if (!SceneAnimationLibrary.Read(loaded.Entities.Single())!.Find(motionId)!.Clip.SameAuthoredClip(Current().Find(motionId)!.Clip))
            throw new Exception("Edited timeline did not persist");
        // A settings-only change must also be committed (frame equality alone is insufficient).
        AnimationClipList.SelectedIndex = 1;
        var settingsOnly = await Open();
        Find<NumericUpDown>(settingsOnly, "AnimationTimelineFps").Value = 20;
        Click(settingsOnly, "AnimationTimelineApply");
        for (int i = 0; i < 100 && Current().Find(motionId)!.Clip.FramesPerSecond != 20; i++) await Task.Delay(20);
        if (Current().Find(motionId)!.Clip.FramesPerSecond != 20 || !Current().Find(motionId)!.Clip.VisualFrames.SequenceEqual(expected))
            throw new Exception("Settings-only timeline commit ignored");
        MoveHistory(false);
        if (Current().Find(motionId)!.Clip.FramesPerSecond != 24) throw new Exception("Settings-only scene undo");

        // Explicit capacity and minimum frame count cannot be bypassed by selecting a repeated visit.
        var bounded = new AnimationPreviewWindow(directory, idle, 1, 0);
        bounded.Show(this);
        if (Find<Button>(bounded, "AnimationTimelineDuplicate").IsEnabled ||
            Find<Button>(bounded, "AnimationTimelineRemove").IsEnabled ||
            Find<Button>(bounded, "AnimationTimelineApply").IsEnabled)
            throw new Exception("Timeline capacity/minimum frame protection");
        Find<NumericUpDown>(bounded, "AnimationTimelineFps").Value = 30;
        if (!Find<Button>(bounded, "AnimationTimelineApply").IsEnabled)
            throw new Exception("Settings-only draft change not recognized");
        Click(bounded, "AnimationTimelineUndo");
        if (Find<Button>(bounded, "AnimationTimelineApply").IsEnabled ||
            Find<NumericUpDown>(bounded, "AnimationTimelineFps").Value != 60)
            throw new Exception("Undo to original settings should clear draft changes");
        bounded.Close();
    }

    /// <summary>Verify versioned frame holds, exact reverse/ping-pong time and real runtime/export playback.</summary>
    private async Task VerifyAnimationHoldsAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Animation holds", Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first = "Assets/Sprites/robot-01.png", second = "Assets/Sprites/robot-02.png";
        var clip = new SceneSpriteAnimation([first, second, first], 60, true, PingPong: true, Reverse: true,
            Regions: [new(0, 0, 16, 16), null, new(16, 0, 16, 16)], Holds: [2, 3, 1]);
        var cursor = new SpriteAnimationCursor(clip);
        int[] expected = [2, 1, 1, 1, 0, 0, 1, 1, 1, 2];
        foreach (int frame in expected)
        {
            if (cursor.CurrentIndex != frame) throw new Exception("Exact reverse ping-pong hold");
            cursor.Advance(1);
        }
        cursor.SeekSequenceIndex(2);
        if (cursor.CurrentIndex != 0 || Math.Abs(cursor.SequenceStartSeconds - 4.0/60) > 1e-10 ||
            Math.Abs(cursor.DurationSeconds - 9.0/60) > 1e-10)
            throw new Exception("Frame hold timeline time");
        cursor.Advance(1);
        if (cursor.CurrentIndex != 0) throw new Exception("Seek did not retain held frame");
        cursor.Advance(1);
        if (cursor.CurrentIndex != 1) throw new Exception("Seek did not advance at boundary");
        var once = new SpriteAnimationCursor(clip with { Loop = false });
        once.Advance(1000);
        if (once.CurrentIndex != 2 || !once.IsComplete) throw new Exception("One-shot timed ping-pong");
        var motion = new SpriteAnimationCursor(clip with { MotionOnly = true });
        motion.Advance(5,true); motion.Advance(1,false);
        if (motion.CurrentIndex != 2 || motion.SequenceIndex != 0) throw new Exception("Timed motion reset");
        var actor = clip.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Timed actor" });
        var component = actor.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId);
        if (component.SchemaVersion != 7 || !SceneSpriteAnimation.Read(actor)!.SameAuthoredClip(clip))
            throw new Exception("Timed clip schema v7");
        foreach (int[] invalid in new[] { new[] { 0, 3, 1 }, new[] { 2, 61, 1 }, new[] { 2, 3 } })
        {
            try { (clip with { Holds=invalid }).Write(actor); throw new Exception("Invalid hold accepted"); }
            catch (InvalidDataException) { }
        }
        // Read-side validation rejects malformed serialized values, not just authoring errors.
        var rawClips = (JsonElement)component.Data["clips"]!;
        foreach (string invalid in new[] { "[0,3,1]", "[2,61,1]", "[2,3]", "[2,1.5,1]", "[2,\"3\",1]" })
        {
            var json = rawClips.GetRawText().Replace("[2,3,1]",invalid,StringComparison.Ordinal);
            using var document = JsonDocument.Parse(json);
            var modified = component with { Data = new(component.Data) { ["clips"]=document.RootElement.Clone() } };
            try { SceneAnimationLibrary.Read(actor with { Components=[modified] }); throw new Exception("Invalid serialized holds accepted"); }
            catch (InvalidDataException) { }
        }
        var uniform = new SceneSpriteAnimation([first,second],60,true,Holds:[1,1]).Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Uniform" });
        if (uniform.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId).SchemaVersion != 1 ||
            SceneSpriteAnimation.Read(uniform)!.HasCustomHolds)
            throw new Exception("Uniform timing must retain legacy schema");
        scene = scene with { Entities=[actor] };
        await _projectService.SaveSceneAsync(project,scene);
        var saved = await _projectService.LoadMainSceneAsync(project);
        if (!SceneSpriteAnimation.Read(saved.Entities.Single())!.SameAuthoredClip(clip))
            throw new Exception("Timed clip scene reload");
        using (var world = EngineRuntimeService.StartScene(directory,saved.Entities,null,1,SceneMovementKeys.Default))
        {
            world.SetPaused(true);
            foreach (int frame in expected)
            {
                var snapshot = world.CaptureSnapshot().Single();
                if (snapshot.SpriteAssetPath != clip.Frames[frame] || snapshot.Region != clip.FrameAt(frame).Region)
                    throw new Exception("Runtime timed playback");
                world.Step();
            }
        }
        // Prefab serialization uses the same component contract.
        var prefab = await _projectService.CreatePrefabAsync(project,"Timed clip",actor);
        if (!SceneSpriteAnimation.Read(await _projectService.InstantiatePrefabAsync(project,prefab))!.SameAuthoredClip(clip))
            throw new Exception("Timed prefab round trip");
        string runtime = Path.Combine(root.FullName,"TimedExportRuntime");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));
        Directory.CreateDirectory(Path.Combine(runtime,"Editor"));
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(runtime,"box2d.txt"),"fixture");
        var exe = await ProjectService.ExportGameAsync(runtime,root.FullName,project,saved);
        string data = Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported = await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedScene = await _projectService.LoadMainSceneAsync(exported);
        if (!SceneSpriteAnimation.Read(exportedScene.Entities.Single())!.SameAuthoredClip(clip) ||
            !File.Exists(Path.Combine(data,first)) || !File.Exists(Path.Combine(data,second)))
            throw new Exception("Timed clip export payload");
        using var exportedWorld = EngineRuntimeService.StartScene(data,exportedScene.Entities,null,1,SceneMovementKeys.Default);
        exportedWorld.SetPaused(true);
        foreach (int frame in expected)
        {
            var snapshot = exportedWorld.CaptureSnapshot().Single();
            if (snapshot.SpriteAssetPath != clip.Frames[frame] || snapshot.Region != clip.FrameAt(frame).Region)
                throw new Exception("Exported timed clip playback");
            exportedWorld.Step();
        }
    }

    /// <summary>Author completion links through the real inspector and verify exact runtime tick ordering.</summary>
    private async Task VerifyAnimationCompletionAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName,"Animation completion",Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first="Assets/Sprites/robot-01.png", second="Assets/Sprites/robot-02.png";
        var intro = new SceneSpriteAnimation([first],60,false,Holds:[2]);
        var idle = new SceneSpriteAnimation([second,first],60,true);
        var actor = intro.Write(new ForgeSceneEntity { Id=Guid.NewGuid(),Name="Transition actor" });
        var library = SceneAnimationLibrary.Read(actor)!;
        Guid idleId=Guid.NewGuid();
        actor=(library with { Clips=library.Clips.Append(new NamedSpriteClip(idleId,"Idle",idle)).ToArray() }).Write(actor);
        scene=scene with { Entities=[actor] };
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(actor.Id);
        ResetHistory(); RefreshHierarchy(actor.Id);
        AnimationClipList.SelectedIndex=0;
        if(!AnimationFinishTarget.IsEnabled||AnimationFinishTarget.Items.Count!=2||AnimationFinishTarget.SelectedIndex!=0)
            throw new Exception("Completion link inspector");
        AnimationFinishTarget.SelectedIndex=1;
        ApplyAnimationFinishTarget.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        SceneAnimationLibrary Current() => SceneAnimationLibrary.Read(_currentScene!.Entities.Single())!;
        if(Current().Default.NextId!=idleId||!UndoMenu.IsEnabled||
            _currentScene!.Entities.Single().Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId).SchemaVersion!=8)
            throw new Exception("Completion link authoring");
        MoveHistory(false);
        if(Current().Default.NextId.HasValue) throw new Exception("Completion link undo");
        MoveHistory(true);
        if(Current().Default.NextId!=idleId) throw new Exception("Completion link redo");
        if(!await SaveCurrentAsync()) throw new Exception("Completion link save");
        var saved=await _projectService.LoadMainSceneAsync(project);
        var savedLibrary=SceneAnimationLibrary.Read(saved.Entities.Single())!;
        if(savedLibrary.Default.NextId!=idleId||!savedLibrary.Default.Clip.SameAuthoredClip(intro))
            throw new Exception("Completion link reload");
        foreach(Guid invalid in new[]{savedLibrary.DefaultId,Guid.NewGuid()})
        {
            try
            {
                (savedLibrary with { Clips=savedLibrary.Clips.Select(c=>c.Id==savedLibrary.DefaultId?c with {NextId=invalid}:c).ToArray() }).Write(actor);
                throw new Exception("Invalid transition link accepted");
            }
            catch(InvalidDataException) { }
        }
        using(var world=EngineRuntimeService.StartScene(directory,saved.Entities,null,1,SceneMovementKeys.Default))
        {
            world.SetPaused(true);
            foreach(string frame in new[]{first,first,second,first,second,first})
            {
                if(world.CaptureSnapshot().Single().SpriteAssetPath!=frame) throw new Exception("Completion transition exact fixed tick");
                world.Step();
            }
        }
        using(var world=EngineRuntimeService.StartScene(directory,saved.Entities,null,1,SceneMovementKeys.Default))
        {
            if(world.Update(5.0/60).StepsExecuted!=5||world.CaptureSnapshot().Single().SpriteAssetPath!=first)
                throw new Exception("Completion transition catch-up ticks");
        }
        var slow=new SpriteAnimationCursor(new SceneSpriteAnimation([first],1,false));
        slow.Advance(59);
        if(slow.Finished) throw new Exception("Completion was one tick early");
        slow.Advance(1);
        if(!slow.Finished) throw new Exception("Completion missed final interval");
        slow.Restart();
        if(slow.Finished) throw new Exception("Completion restart");
        // A loop may retain a dormant link, but must never trigger it.
        var looping=savedLibrary.Replace(savedLibrary.DefaultId,intro with {Loop=true}).Write(actor);
        using(var world=EngineRuntimeService.StartScene(directory,[looping],null,1,SceneMovementKeys.Default))
        {
            world.SetPaused(true);
            for(int i=0;i<5;i++) world.Step();
            if(world.CaptureSnapshot().Single().SpriteAssetPath!=first) throw new Exception("Loop must not trigger completion link");
        }
        // Removing the target clears only its inbound link; rollback restores both.
        RefreshHierarchy(actor.Id);
        AnimationClipList.SelectedIndex=1;
        ClearAnimation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(Current().Clips.Length!=1||Current().Default.NextId.HasValue)
            throw new Exception("Removed target retained dangling link");
        MoveHistory(false);
        if(Current().Default.NextId!=idleId||Current().Clips.Length!=2)
            throw new Exception("Undo failed to restore completion link");
    }

    /// <summary>Compile, author, remap and dispatch exact one-shot completion edges with real native playback.</summary>
    private async Task VerifyAnimationCompletionEventAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateFromTemplateAsync(root.FullName,"Animation completion event",Path.GetFullPath("samples/2D-Demo"));
        var scene = await _projectService.CreateSceneAsync(project,"Clip finished");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first="Assets/Sprites/robot-01.png", second="Assets/Sprites/robot-02.png", third="Assets/Sprites/completion.png";
        File.Copy(Path.Combine(directory,first),Path.Combine(directory,third));
        var intro = new SceneSpriteAnimation([first],60,false,Holds:[2]);
        var actor = intro.Write(new ForgeSceneEntity { Id=Guid.NewGuid(),Name="Completion actor" });
        var original=SceneAnimationLibrary.Read(actor)!;
        Guid idleId=Guid.NewGuid(), overrideId=Guid.NewGuid();
        var library=original with { Clips=[original.Default with { NextId=idleId },
            new(idleId,"Idle",new([second],60,true)),new(overrideId,"Override",new([third],60,true))] };
        actor=library.Write(actor);
        scene=scene with { Entities=[actor] };
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Completion event",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneAnimations:ProjectService.GraphAnimations(scene),animationClips:ProjectService.GraphAnimationClips(scene));
        Guid counter=draft.AddVariable("Completions",0), end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid completed=draft.AddNode(GraphNodeTypes.AnimationCompleted,40,220);
        draft.SetProperties(completed,"",actor.Id,0,animationClipId:library.DefaultId);
        Guid add=draft.AddNode(GraphNodeTypes.AddInt,240,220);
        draft.SetProperties(add,"",counter,1);
        Guid select=draft.AddNode(GraphNodeTypes.SelectAnimation,440,220);
        draft.SetProperties(select,"",actor.Id,0,animationClipId:overrideId);
        draft.Connect(completed,"out",add); draft.Connect(add,"out",select); draft.Connect(select,"out",end);
        var beforeDuplicate=draft.Document;
        Guid secondEvent=draft.AddNode(GraphNodeTypes.AnimationCompleted,40,420);
        try { draft.SetProperties(secondEvent,"",actor.Id,0,animationClipId:library.DefaultId); throw new Exception("Duplicate completion accepted"); }
        catch(InvalidOperationException) { }
        draft.Undo(false);
        if(!ReferenceEquals(draft.Document,beforeDuplicate)) throw new Exception("Completion draft undo");
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            Find<TextBox>(dialog,"FindGraphNodeText").Text=completed.ToString("D"); await Task.Delay(80);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(80);
            var target=Find<ComboBox>(dialog,"GraphAnimationTargetInput");
            var clip=Find<ComboBox>(dialog,"GraphAnimationClipInput");
            if(target.Items.Count!=1||!target.SelectedItem!.ToString()!.Contains(actor.Name)||clip.Items.Count!=3||
                !clip.SelectedItem!.ToString()!.Contains("Default")) throw new Exception("Completion event inspector selectors");
            clip.SelectedItem=clip.Items.Cast<object>().Single(x=>x.ToString()!.Contains("Idle"));
            Action("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!Find<ComboBox>(dialog,"GraphAnimationClipInput").SelectedItem!.ToString()!.Contains("Idle"))
                throw new Exception("Completion event inspector apply");
            Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(!Find<ComboBox>(dialog,"GraphAnimationClipInput").SelectedItem!.ToString()!.Contains("Default"))
                throw new Exception("Completion event inspector undo");
        }
        finally { dialog.Close(false); await opened; }
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source?.Digest)
            throw new Exception("Completion inspector wrote cancelled draft");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Completion copy");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy);
        Guid copiedActor=copy.Entities.Single().Id;
        if(copyGraph is null||copiedActor==actor.Id||!copyGraph.Compiled.Instantiate().HasAnimationCompletion(copiedActor,library.DefaultId)||
            copyGraph.Compiled.Instantiate().HasAnimationCompletion(actor.Id,library.DefaultId))
            throw new Exception("Completion event scene UUID remap");
        try
        {
            var removed=scene with { Entities=[intro.Write(new ForgeSceneEntity { Id=actor.Id, Name=actor.Name })] };
            await ProjectService.LoadSceneGraphAsync(project,removed);
            throw new Exception("Missing override clip not rejected");
        }
        catch(GraphDiagnosticException error) when(error.Code=="GRAPH_REFERENCE") { }

        int Count(EngineRuntimeService world)=>world.InspectLogic()!.Variables.Single(v=>v.Id==counter).Value;
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            world.SetPaused(true);
            world.Step();
            if(Count(world)!=0||world.CaptureSnapshot().Single().SpriteAssetPath!=first) throw new Exception("Completion event early");
            world.Step();
            var debug=world.InspectLogic()!;
            if(Count(world)!=1||world.CaptureSnapshot().Single().SpriteAssetPath!=third||
                debug.EventType!="GraphAnimationCompleted"||debug.EntityId!=actor.Id||debug.ClipId!=library.DefaultId)
                throw new Exception("Completion dispatch did not override automatic transition or trace source");
            for(int i=0;i<6;i++) world.Step();
            if(Count(world)!=1) throw new Exception("Completion event repeated");
        }
        // No timers or transitions: the graph binding alone forces correct fixed slicing during catch-up.
        var noTransition=(library with { Clips=library.Clips.Select(c=>c with {NextId=null}).ToArray() }).Write(actor);
        using(var world=EngineRuntimeService.StartScene(directory,[noTransition],null,1,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            if(world.Update(5.0/60).StepsExecuted!=5||Count(world)!=1||world.CaptureSnapshot().Single().SpriteAssetPath!=third)
                throw new Exception("Batched completion event");
        }
        // A held one-shot has no repeated edge; a graph restart re-arms it.
        var repeat=new SceneGraphDraft(draft.Document,[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneAnimations:ProjectService.GraphAnimations(scene),animationClips:ProjectService.GraphAnimationClips(scene));
        repeat.Remove(select);
        repeat.Connect(add,"out",end);
        Guid timer=repeat.AddNode(GraphNodeTypes.Timer,40,420);
        repeat.SetProperties(timer,"",null,4,repeat:false);
        Guid restart=repeat.AddNode(GraphNodeTypes.ControlAnimation,240,420);
        repeat.SetProperties(restart,"restart",actor.Id,0);
        repeat.Connect(timer,"out",restart); repeat.Connect(restart,"out",end);
        using(var world=EngineRuntimeService.StartScene(directory,[noTransition],null,1,SceneMovementKeys.Default,graph:repeat.Compile()))
        {
            world.SetPaused(true);
            for(int i=1;i<=8;i++)
            {
                world.Step();
                if(Count(world)!=(i<2?0:i<6?1:2)) throw new Exception("Restart completion edge or repeated held result");
            }
        }
        var looping=library.Replace(library.DefaultId,intro with {Loop=true}).Write(actor);
        using(var world=EngineRuntimeService.StartScene(directory,[looping],null,1,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            world.SetPaused(true);
            for(int i=0;i<8;i++) world.Step();
            if(Count(world)!=0) throw new Exception("Loop dispatched completion");
        }
    }

    /// <summary>Stable frame markers follow authored frames, not repeated atlas pixels or playback visits.</summary>
    private async Task VerifyAnimationMarkersAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Animation markers",Path.GetFullPath("samples/2D-Demo"));
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string atlas="Assets/Sprites/robot-01.png", whole="Assets/Sprites/robot-02.png";
        var left=new TileSourceRect(0,0,16,16); var right=new TileSourceRect(16,0,16,16);
        var originalMarker=new AnimationFrameMarker(Guid.NewGuid(),"Step");
        var clip=new SceneSpriteAnimation([atlas,atlas,whole],12,true,PingPong:true,Reverse:true,
            Regions:[left,right,null],Holds:[2,1,1],Markers:[originalMarker,null,null]);
        var actor=clip.Write(new ForgeSceneEntity {Id=Guid.NewGuid(),Name="Marker actor"});
        var component=actor.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId);
        if(component.SchemaVersion!=9||!SceneSpriteAnimation.Read(actor)!.SameAuthoredClip(clip))
            throw new Exception("Marker library v9 roundtrip");
        foreach(var invalid in new AnimationFrameMarker?[][] {
            [originalMarker,originalMarker,null],[originalMarker,null],[new(Guid.Empty,"Invalid"),null,null],
            [new(Guid.NewGuid()," "),null,null] })
        {
            try { (clip with {Markers=invalid}).Write(actor); throw new Exception("Malformed markers accepted"); }
            catch(InvalidDataException) { }
        }
        var raw=(JsonElement)component.Data["clips"]!;
        using(var modified=JsonDocument.Parse(raw.GetRawText().Replace("\"name\":\"Step\"","\"name\":\" \"",StringComparison.Ordinal)))
        {
            try { SceneAnimationLibrary.Read(actor with {Components=[component with {Data=new(component.Data) {["clips"]=modified.RootElement.Clone()}}]}); throw new Exception("Malformed serialized marker accepted"); }
            catch(InvalidDataException) { }
        }
        scene=scene with {Entities=[actor]};
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(actor.Id); ResetHistory(); RefreshHierarchy(actor.Id);
        AnimationFrameList.SelectedIndex=0;
        var baseline=_currentScene;
        byte[] before=File.ReadAllBytes(scene.SceneFilePath);
        T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task<AnimationPreviewWindow> Open()
        {
            EditAnimationTimeline.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100;i++)
            {
                if(OwnedWindows.OfType<AnimationPreviewWindow>().FirstOrDefault(w=>w.IsVisible) is {} window) return window;
                await Task.Delay(20);
            }
            throw new Exception("Marker timeline window");
        }
        void Click(AnimationPreviewWindow window,string name)
        {
            var button=Find<Button>(window,name);
            if(!button.IsEnabled) throw new Exception("Marker draft action disabled "+name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task Set(AnimationPreviewWindow window,string name)
        {
            Find<TextBox>(window,"AnimationTimelineMarkerName").Text=name;
            await Task.Delay(30);
            Click(window,"AnimationTimelineSetMarker");
        }
        var edit=await Open();
        if(Find<TextBox>(edit,"AnimationTimelineMarkerName").Text!="Step"||edit.CurrentRegion!=left)
            throw new Exception("Marker initial authored selection");
        await Set(edit,"Step renamed");
        Click(edit,"AnimationTimelineCancel"); await Task.Delay(30);
        if(!ReferenceEquals(baseline,_currentScene)||!before.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||UndoMenu.IsEnabled)
            throw new Exception("Cancelled marker draft wrote scene");
        edit=await Open();
        await Set(edit,"Step renamed");
        Click(edit,"AnimationTimelineDuplicate");
        if(!string.IsNullOrEmpty(Find<TextBox>(edit,"AnimationTimelineMarkerName").Text))
            throw new Exception("Duplicated frame reused a marker identity");
        await Set(edit,"Impact");
        Click(edit,"AnimationTimelineMoveAfter");
        if(Find<TextBox>(edit,"AnimationTimelineMarkerName").Text!="Impact"||edit.CurrentRegion!=left)
            throw new Exception("Marker did not follow frame move");
        Click(edit,"AnimationTimelineRemoveMarker");
        if(!string.IsNullOrEmpty(Find<TextBox>(edit,"AnimationTimelineMarkerName").Text)) throw new Exception("Marker removal");
        Click(edit,"AnimationTimelineUndo");
        if(Find<TextBox>(edit,"AnimationTimelineMarkerName").Text!="Impact") throw new Exception("Marker local undo");
        Click(edit,"AnimationTimelineApply");
        for(int i=0;i<100&&ReferenceEquals(baseline,_currentScene);i++) await Task.Delay(20);
        SceneAnimationLibrary Current()=>SceneAnimationLibrary.Read(_currentScene!.Entities.Single())!;
        var changed=Current().Default.Clip;
        var impact=changed.MarkerAt(2);
        if(changed.Frames.Length!=4||changed.MarkerAt(0)!=(originalMarker with {Name="Step renamed"})||
            changed.MarkerAt(1)!=null||impact is null||impact.Id==originalMarker.Id||impact.Name!="Impact"||
            changed.FrameAt(2).Region!=left||changed.HoldAt(2)!=2||changed.MarkerAt(3)!=null||!UndoMenu.IsEnabled)
            throw new Exception("Marker timeline apply lost stable identity, frame or hold");
        MoveHistory(false);
        if(!Current().Default.Clip.SameAuthoredClip(clip)) throw new Exception("Marker scene undo");
        MoveHistory(true);
        if(!Current().Default.Clip.SameAuthoredClip(changed)||!await SaveCurrentAsync()) throw new Exception("Marker scene redo/save");
        var saved=await _projectService.LoadMainSceneAsync(project);
        if(!SceneSpriteAnimation.Read(saved.Entities.Single())!.SameAuthoredClip(changed))
            throw new Exception("Marker save reload");
        var prefab=await _projectService.CreatePrefabAsync(project,"Marked clip",saved.Entities.Single());
        if(!SceneSpriteAnimation.Read(await _projectService.InstantiatePrefabAsync(project,prefab))!.SameAuthoredClip(changed))
            throw new Exception("Marker prefab roundtrip");
        RefreshHierarchy(actor.Id);
        AnimationClipList.SelectedIndex=0;
        DuplicateAnimationClip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var duplicate=Current().Find(_animationClipId)!.Clip;
        if(duplicate.MarkerAt(0)?.Name!=changed.MarkerAt(0)?.Name||duplicate.MarkerAt(2)?.Name!=impact.Name||
            duplicate.MarkerAt(0)?.Id==originalMarker.Id||duplicate.MarkerAt(2)?.Id==impact.Id)
            throw new Exception("Duplicated clip did not create independent marker identities");
        MoveHistory(false);
        if(Current().Clips.Length!=1) throw new Exception("Marker clip duplicate undo");
        // Existing inspector frame-order operations must also carry marker identity.
        RefreshHierarchy(actor.Id); AnimationFrameList.SelectedIndex=2;
        MoveAnimationFrameUp.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(Current().Default.Clip.MarkerAt(1)?.Id!=impact.Id||Current().Default.Clip.HoldAt(1)!=2)
            throw new Exception("Legacy frame reorder lost marker");
        MoveHistory(false);
        if(!Current().Default.Clip.SameAuthoredClip(changed)) throw new Exception("Legacy frame reorder undo");
    }

    /// <summary>Marker subscriptions retain stable identities and fire exact authored visits in real gameplay.</summary>
    private async Task VerifyAnimationMarkerEventAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Marker event",Path.GetFullPath("samples/2D-Demo"));
        var scene=await _projectService.CreateSceneAsync(project,"Frame marker events");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first="Assets/Sprites/robot-01.png",second="Assets/Sprites/robot-02.png";
        AnimationFrameMarker[] marks=[new(Guid.NewGuid(),"Left"),new(Guid.NewGuid(),"Middle"),new(Guid.NewGuid(),"Right")];
        var clip=new SceneSpriteAnimation([first,second,first],60,true,PingPong:true,Reverse:true,
            Holds:[2,3,1],Markers:marks);
        var actor=clip.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Marked actor"});
        var other=new SceneSpriteAnimation([first],60,true).Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Unmarked"});
        scene=scene with {Entities=[actor,other]};
        await _projectService.SaveSceneAsync(project,scene);
        var library=SceneAnimationLibrary.Read(actor)!;
        try
        {
            (library with {Clips=library.Clips.Append(new NamedSpriteClip(Guid.NewGuid(),"Duplicate markers",clip)).ToArray()}).Write(actor);
            throw new Exception("Marker reused across clips");
        }
        catch(InvalidDataException) { }
        var draft=SceneGraphDraft.Create("Marker events",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneAnimations:ProjectService.GraphAnimations(scene),animationClips:ProjectService.GraphAnimationClips(scene),
            animationMarkers:ProjectService.GraphAnimationMarkers(scene));
        Guid end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid[] counters=new Guid[3],entries=new Guid[3];
        for(int i=0;i<3;i++)
        {
            counters[i]=draft.AddVariable(marks[i].Name,0);
            entries[i]=draft.AddNode(GraphNodeTypes.AnimationMarker,40,220+150*i);
            // Auto-selecting initial pairs is deterministic by UUID; choose explicit unused markers.
            draft.SetProperties(entries[i],"",actor.Id,0,animationMarkerId:marks[i].Id);
            Guid add=draft.AddNode(GraphNodeTypes.AddInt,240,220+150*i);
            draft.SetProperties(add,"",counters[i],1);
            draft.Connect(entries[i],"out",add); draft.Connect(add,"out",end);
        }
        try { draft.AddNode(GraphNodeTypes.AnimationMarker,40,800); throw new Exception("Duplicate marker binding accepted"); }
        catch(InvalidOperationException) { }
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            Find<TextBox>(dialog,"FindGraphNodeText").Text=entries[1].ToString("D"); await Task.Delay(80);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(80);
            var target=Find<ComboBox>(dialog,"GraphMarkerTargetInput"); var marker=Find<ComboBox>(dialog,"GraphMarkerInput");
            if(target.Items.Count!=1||!target.SelectedItem!.ToString()!.Contains(actor.Name)||marker.Items.Count!=3||
                !marker.SelectedItem!.ToString()!.Contains("Middle")) throw new Exception("Marker event inspector");
        }
        finally { dialog.Close(false); await opened; }
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source?.Digest)
            throw new Exception("Marker inspector wrote draft");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Marker copy");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy);
        Guid copyActor=copy.Entities.Single(e=>e.Name==actor.Name).Id;
        if(copyGraph is null||copyActor==actor.Id||marks.Any(m=>!copyGraph.Compiled.Instantiate().HasAnimationMarker(copyActor,m.Id)))
            throw new Exception("Marker event copy did not remap entity");
        var renamed=library.Replace(library.DefaultId,clip with {Markers=[marks[0] with {Name="Renamed"},marks[1],marks[2]]}).Write(actor);
        if(await ProjectService.LoadSceneGraphAsync(project,scene with {Entities=[renamed,other]}) is null)
            throw new Exception("Marker rename broke UUID binding");
        try
        {
            await ProjectService.LoadSceneGraphAsync(project,scene with {Entities=[library.Replace(library.DefaultId,clip with{Markers=[null,marks[1],marks[2]]}).Write(actor),other]});
            throw new Exception("Missing marker not rejected");
        }
        catch(GraphDiagnosticException error) when(error.Code=="GRAPH_REFERENCE") { }
        int[] Counts(EngineRuntimeService world)=>counters.Select(id=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value).ToArray();
        int[][] expected=[[0,1,1],[0,1,1],[0,1,1],[1,1,1],[1,1,1],[1,2,1],[1,2,1],[1,2,1],[1,2,2],[1,3,2]];
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            world.SetPaused(true);
            for(int i=0;i<expected.Length;i++)
            {
                world.Step();
                if(!Counts(world).SequenceEqual(expected[i])) throw new Exception("Marker held/reverse/ping-pong tick "+(i+1));
                if(i==0)
                {
                    var debug=world.InspectLogic()!;
                    if(debug.EventType!="GraphAnimationMarker"||debug.EntityId!=actor.Id||debug.ClipId!=library.DefaultId||
                        debug.MarkerId!=marks[1].Id) throw new Exception("Marker ordering/debug trace");
                }
            }
        }
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            if(world.Update(5.0/60).StepsExecuted!=5||!Counts(world).SequenceEqual(expected[4])||
                world.Update(5.0/60).StepsExecuted!=5||!Counts(world).SequenceEqual(expected[9]))
                throw new Exception("Marker catch-up lost phase visits");
        }
        // Direct cursor checks for single-frame loop, pause/restart and inactive motion-only clip.
        var single=new SpriteAnimationCursor(new SceneSpriteAnimation([first],60,true,Markers:[marks[0]]));
        single.Pause();
        if(single.AdvanceMarked(false)!=(null,null)) throw new Exception("Paused marker");
        single.Resume();
        if(single.AdvanceMarked(false)!=(marks[0],null)||single.AdvanceMarked(false)!=(null,marks[0]))
            throw new Exception("Single-frame marker loop visits");
        single.Restart();
        if(single.AdvanceMarked(false)!=(marks[0],null)) throw new Exception("Marker restart");
        var motion=new SpriteAnimationCursor(new SceneSpriteAnimation([first],60,true,MotionOnly:true,Markers:[marks[0]]));
        if(motion.AdvanceMarked(false)!=(null,null)||motion.AdvanceMarked(true)!=(marks[0],null)||
            motion.AdvanceMarked(false)!=(null,null)||motion.AdvanceMarked(true)!=(marks[0],null))
            throw new Exception("Motion-only marker reentry");
    }

    /// <summary>Exercises the shipped animation lab through real fixed steps, HUD input and exported project data.</summary>
    private async Task VerifyAnimationLabAsync(DirectoryInfo root)
    {
        string template=Path.GetFullPath("samples/2D-Demo");
        var sourcePath=Path.Combine(template,"Scenes/Main.forgeScene");
        byte[] source=File.ReadAllBytes(sourcePath);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Animation lab",template,animationLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var actor=scene.Entities.Single();
        var library=SceneAnimationLibrary.Read(actor)!;
        var pulse=library.Clips.Single(c=>c.Id!=library.DefaultId);
        if(pulse.NextId!=library.DefaultId||pulse.Clip.FramesPerSecond!=6||
            !pulse.Clip.Holds!.SequenceEqual(new[]{2,3,1})||pulse.Clip.MarkerAt(1) is null)
            throw new Exception("Animation lab content");
        var hud=SceneHud.Read(scene);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Missing lab graph");
        Guid phase=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("AnimationLabPhase")).Id;
        Guid marks=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("AnimationLabMarks")).Id;
        Guid done=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("AnimationLabDone")).Id;
        Guid frame=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("AnimationLabSampleFrame")).Id;
        Guid progress=graph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("AnimationLabSampleProgress")).Id;
        Guid play=hud.Buttons.Single(b=>b.Text==EditorLocalization.Get("AnimationLabPlay")).Id;
        Guid toggle=hud.Buttons.Single(b=>b.Text==EditorLocalization.Get("AnimationLabToggle")).Id;
        Guid sample=hud.Buttons.Single(b=>b.Text==EditorLocalization.Get("AnimationLabSample")).Id;
        if(hud.Buttons.Length!=3||hud.Texts.Count(t=>t.Binding is not null)!=5||
            TemplateAnimationLabOption.Content?.ToString()!=EditorLocalization.Get("TemplateAnimationLab"))
            throw new Exception("Animation lab welcome or HUD");
        void Run(EngineRuntimeService world)
        {
            world.SetPaused(true); world.SetPreviewFocus(true);
            int Value(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
            void Check(int p,int m,int d)
            {
                if(Value(phase)!=p||Value(marks)!=m||Value(done)!=d)
                    throw new Exception($"Animation lab values: {Value(phase)}/{Value(marks)}/{Value(done)}, expected {p}/{m}/{d}");
            }
            Check(0,0,0);
            if(!world.SetGraphKey("P",true)) throw new Exception("Animation lab key rejected");
            world.Step(); Check(1,0,0); world.SetGraphKey("P",false);
            for(int i=1;i<19;i++) world.Step();
            Check(1,0,0);
            world.Step(); Check(2,1,0);
            if(world.CaptureSnapshot().Single().SpriteAssetPath!=pulse.Clip.Frames[1])
                throw new Exception("Animation lab peak sprite");
            if(!world.QueueHudClick(play)) throw new Exception("Animation lab button rejected");
            world.Step(); Check(2,1,0);
            for(int i=21;i<59;i++) world.Step();
            Check(2,1,0);
            world.Step(); Check(0,1,1);
            if(world.CaptureSnapshot().Single().SpriteAssetPath!=library.Default.Clip.Frames[0])
                throw new Exception("Animation lab idle link");
            world.Step(); Check(0,1,1);
            if(!world.QueueHudClick(play)) throw new Exception("Animation lab second play rejected");
            for(int i=0;i<60;i++) world.Step();
            Check(0,2,2);
            if(!world.QueueHudClick(play)) throw new Exception("Lab third play");
            for(int i=0;i<10;i++)world.Step();
            Check(1,2,2);
            if(!world.SetGraphKey("T",true))throw new Exception("Lab toggle key");
            world.Step();world.SetGraphKey("T",false);
            for(int i=0;i<5;i++)world.Step();
            if(!world.QueueHudClick(sample))throw new Exception("Lab snapshot HUD");
            world.Step();
            if(Value(frame)!=1||Value(progress)!=16)throw new Exception("Lab snapshot exact paused cursor");
            Check(1,2,2);
            if(!world.QueueHudClick(toggle))throw new Exception("Lab resume HUD");
            world.Step();
            for(int i=0;i<9;i++)world.Step();
            Check(2,3,2);
            if(!world.SetGraphKey("R",true))throw new Exception("Lab snapshot key");
            world.Step();world.SetGraphKey("R",false);
            if(Value(frame)!=2||Value(progress)!=33)throw new Exception("Lab snapshot pre-command timing");
            for(int i=0;i<39;i++)world.Step();
            Check(0,3,3);
            if(Value(frame)!=2||Value(progress)!=33)throw new Exception("Lab snapshot changed without request");
        }
        string dir=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var world=EngineRuntimeService.StartScene(dir,scene.Entities,null,1,SceneMovementKeys.Default,
            graph:graph.Compiled,hud:hud)) Run(world);
        string runtime=Path.Combine(root.FullName,"AnimationLabRuntime");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));
        Directory.CreateDirectory(Path.Combine(runtime,"Editor"));
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(runtime,"box2d.txt"),"fixture");
        string exe=await ProjectService.ExportGameAsync(runtime,root.FullName,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported=await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene)??throw new Exception("Export lab graph");
        using(var world=EngineRuntimeService.StartScene(data,exportedScene.Entities,null,1,SceneMovementKeys.Default,
            graph:exportedGraph.Compiled,hud:SceneHud.Read(exportedScene))) Run(world);
        if(!source.SequenceEqual(File.ReadAllBytes(sourcePath))||!File.Exists(Path.Combine(dir,"README.md")))
            throw new Exception("Animation lab modified the installed template");
    }

    /// <summary>Live F5 diagnostics show the same committed cursor as the graph and never appear in Game.exe.</summary>
    private async Task VerifyAnimationInspectionAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Animation inspection",Path.GetFullPath("samples/2D-Demo"));
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var original=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        var actor=new SceneSpriteAnimation(["Assets/Sprites/robot-01.png","Assets/Sprites/robot-02.png"],60,false,Holds:[2,2])
            .Write(original with {Name="Inspected actor"});
        var library=SceneAnimationLibrary.Read(actor)!;
        scene=scene with {Entities=[actor]};
        await _projectService.SaveSceneAsync(project,scene);
        byte[] source=File.ReadAllBytes(scene.SceneFilePath);
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,SceneMovementKeys.Default);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        preview.Show();
        try
        {
            await Task.Delay(60);
            world.SetPaused(true);preview.SetPlaybackState(true);preview.Render(world.CaptureSnapshot());
            var button=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="AnimationInspectButton");
            if(!button.IsVisible||preview.AnimationInspection is not null)throw new Exception("Animation inspector default state");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string Report(int frame,int position,int progress,string status)=>EditorLocalization.Format("AnimationInspectRow",
                actor.Name+" ["+actor.Id.ToString("N")[..8]+"]",library.Default.Name,frame,2,position,2,progress,EditorLocalization.Get(status));
            void Check(int frame,int position,int progress,string status)
            {
                string report=preview.AnimationInspection??throw new Exception("Animation inspector hidden");
                if(!report.Contains(EditorLocalization.Format("AnimationInspectCount",1))||!report.Contains(Report(frame,position,progress,status)))
                    throw new Exception("Animation inspection mismatch: "+report);
            }
            Check(1,1,0,"AnimationInspectActive");
            world.Step();preview.Render(world.CaptureSnapshot());Check(1,1,25,"AnimationInspectActive");
            world.Step();preview.Render(world.CaptureSnapshot());Check(2,2,50,"AnimationInspectActive");
            await Task.Delay(80);
            CaptureTestWindow(preview,"animation-live-inspection");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(preview.AnimationInspection is not null)throw new Exception("Animation inspector hide");
            world.Step();world.Step();preview.Render(world.CaptureSnapshot());
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(2,2,100,"AnimationInspectFinished");
            if(world.InspectAnimationStates(0).Length!=0||world.InspectAnimationStates(1).Single().Sample.ProgressPercent!=100||
                !source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Animation inspection changed source or bounded read");
        }
        finally {preview.Close();}
        world.Dispose();
        var many=Enumerable.Range(0,40).Select(i=>actor with {Id=Guid.NewGuid(),Name="Cursor "+i}).ToArray();
        using(var manyWorld=EngineRuntimeService.StartScene(directory,many,null,1,SceneMovementKeys.Default))
            if(manyWorld.AnimationInspectionCount!=40||manyWorld.InspectAnimationStates(100).Length!=32||
                manyWorld.InspectAnimationStates(1).Single().EntityId!=many[0].Id)
                throw new Exception("Animation inspection bound or ordering");
        var game=RuntimePreviewWindow.OpenGame(project.ProjectFilePath,Path.Combine(root.FullName,"Animation inspection saves"));
        try
        {
            game.Show();await Task.Delay(60);
            var button=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="AnimationInspectButton");
            if(button.IsVisible||game.AnimationInspection is not null)throw new Exception("Standalone exposed animation diagnostics");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(game.AnimationInspection is not null)throw new Exception("Standalone diagnostic activation");
        }
        finally {game.Close();}
    }

    /// <summary>Reads actual fixed-tick cursor state through saved graph nodes, including reverse ping-pong and holds.</summary>
    private async Task VerifyAnimationStateReadAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Animation state reader",Path.GetFullPath("samples/2D-Demo"));
        var scene=await _projectService.CreateSceneAsync(project,"Cursor reader");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string first="Assets/Sprites/robot-01.png",second="Assets/Sprites/robot-02.png";
        var clip=new SceneSpriteAnimation([first,second,first],60,false,PingPong:true,Reverse:true,Holds:[2,3,1]);
        var actor=clip.Write(new ForgeSceneEntity {Id=Guid.NewGuid(),Name="Cursor actor"});
        var library=SceneAnimationLibrary.Read(actor)!;
        Guid loopId=Guid.NewGuid();
        actor=(library with {Clips=[library.Default,new(loopId,"Loop",clip with {Loop=true})]}).Write(actor);
        scene=scene with {Entities=[actor]};
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Animation state",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneAnimations:ProjectService.GraphAnimations(scene),animationClips:ProjectService.GraphAnimationClips(scene));
        var fields=new[]{"frame","sequence","progress_percent","paused","finished","frame_count","sequence_length"};
        var vars=fields.Select(field=>draft.AddVariable(field,-1)).ToArray();
        Guid end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid timer=draft.AddNode(GraphNodeTypes.Timer,0,180);
        draft.SetProperties(timer,"",null,1,repeat:true);
        Guid previous=timer,firstRead=Guid.Empty;
        for(int i=0;i<fields.Length;i++)
        {
            Guid read=draft.AddNode(GraphNodeTypes.ReadAnimationState,220*(i+1),180);
            draft.SetProperties(read,fields[i],actor.Id,0,otherEntity:vars[i]);
            draft.Connect(previous,"out",read); previous=read;
            if(i==0) firstRead=read;
        }
        draft.Connect(previous,"out",end);
        foreach(var (key,action) in new[]{("P","pause"),("R","resume"),("T","restart"),("L","select")})
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,0,400);
            draft.SetProperties(entry,key,null,0);
            var command=draft.AddNode(action=="select"?GraphNodeTypes.SelectAnimation:GraphNodeTypes.ControlAnimation,220,400);
            draft.SetProperties(command,action,actor.Id,0,animationClipId:action=="select"?loopId:null);
            draft.Connect(entry,"out",command); draft.Connect(command,"out",end);
        }
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            await Task.Delay(100);
            Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            Find<TextBox>(dialog,"FindGraphNodeText").Text=firstRead.ToString("D"); await Task.Delay(75);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(75);
            var target=Find<ComboBox>(dialog,"ReadAnimationTargetInput");
            var field=Find<ComboBox>(dialog,"ReadAnimationFieldInput");
            var variable=Find<ComboBox>(dialog,"ReadAnimationVariableInput");
            if(target.Items.Count!=1||field.Items.Count!=7||variable.Items.Count!=7||
                !target.SelectedItem!.ToString()!.Contains(actor.Name)||field.SelectedIndex!=0)
                throw new Exception("Animation read inspector");
            field.SelectedIndex=2;
            Action("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(75);
            if(Find<ComboBox>(dialog,"ReadAnimationFieldInput").SelectedIndex!=2) throw new Exception("Animation field apply");
            Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(75);
            if(Find<ComboBox>(dialog,"ReadAnimationFieldInput").SelectedIndex!=0) throw new Exception("Animation field undo");
        }
        finally {dialog.Close(false);await opened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source?.Digest) throw new Exception("Cancelled read graph changed disk");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Cursor copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Cursor copy graph");
        if(copied.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.ReadAnimationState)
            .Any(n=>SceneGraphDraft.ReadId(n,"entity_id")!=copy.Entities.Single().Id))
            throw new Exception("Cursor read copy remap");
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,SceneMovementKeys.Default,graph:saved.Compiled);
        world.SetPaused(true); world.SetPreviewFocus(true);
        var reader=(IGraphAnimationStateReader)world;
        if(!reader.TryReadAnimationState(actor.Id,out var initial)||initial.FrameNumber!=3||initial.SequenceNumber!=1||initial.ProgressPercent!=0||
           reader.TryReadAnimationState(Guid.NewGuid(),out _)) throw new Exception("Initial cursor snapshot");
        void Check(int frame,int sequence,int progress,int paused,int finished,int length=5)
        {
            int[] actual=vars.Select(id=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value).ToArray();
            int[] expected=[frame,sequence,progress,paused,finished,3,length];
            if(!actual.SequenceEqual(expected)) throw new Exception($"Cursor fields {string.Join(",",actual)} != {string.Join(",",expected)}");
        }
        void Key(string key)
        {
            if(!world.SetGraphKey(key,true))throw new Exception("Missing cursor key "+key);
            world.Step();world.SetGraphKey(key,false);
        }
        world.Step();Check(2,2,10,0,0);
        Key("P");Check(2,2,10,1,0);
        world.Step();Check(2,2,10,1,0);
        Key("R");Check(2,2,20,0,0);
        world.Step();Check(2,2,30,0,0);
        world.Step();Check(1,3,40,0,0);
        for(int i=0;i<5;i++)world.Step();
        Check(3,5,90,0,0);
        world.Step();Check(3,5,100,0,1);
        world.Step();Check(3,5,100,0,1);
        Key("T");Check(2,2,10,0,0);
        Key("L");Check(2,2,11,0,0,4);
        for(int i=0;i<8;i++)world.Step();
        Check(3,1,0,0,0,4);
        if(!reader.TryReadAnimationState(actor.Id,out var live)||live.ClipId!=loopId)throw new Exception("Loop identity");
    }

    /// <summary>Tests the transition board as a private, undoable routing editor through the actual inspector.</summary>
    private async Task VerifyAnimationTransitionBoardAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Animation transition board",Path.GetFullPath("samples/2D-Demo"));
        var scene=await _projectService.LoadMainSceneAsync(project);
        const string first="Assets/Sprites/robot-01.png",second="Assets/Sprites/robot-02.png";
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid(),loop=Guid.NewGuid();
        var mark=new AnimationFrameMarker(Guid.NewGuid(),"Peak");
        var clip=new SceneSpriteAnimation([first,second],12,false,Holds:[2,1],Markers:[null,mark]);
        var library=new SceneAnimationLibrary(a,[new(a,"A",clip,b),new(b,"B",clip with {Markers=null}),
            new(c,"C",new([first],6,false),a),new(loop,"Loop",new([second],6,true),b)]);
        var draft=new AnimationTransitionDraft(library);
        if(draft.Changed||draft.CanUndo||!draft.SetNext(b,a)||!draft.CompletionCycles().SetEquals([a,b])||
            draft.Library.Find(c)!.NextId!=a||!draft.SetMoving(b)||!draft.SetDefault(b)||draft.Library.MovingId is not null)
            throw new Exception("Animation routing transitions or cycles");
        draft.Move(false); if(draft.Library.MovingId!=b||draft.Library.DefaultId!=a) throw new Exception("Routing undo role");
        draft.Move(true); if(draft.Library.DefaultId!=b||draft.Library.MovingId is not null) throw new Exception("Routing redo role");
        foreach(var target in new[]{b,Guid.NewGuid()})
        {
            try { draft.SetNext(b,target); throw new Exception("Invalid routing target accepted"); }
            catch(InvalidDataException) {}
        }
        try { draft.SetMoving(b); throw new Exception("Default clip accepted as movement"); }
        catch(InvalidDataException) {}
        var actor=library.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Routing actor"});
        scene=scene with {Entities=[actor]};
        await _projectService.SaveSceneAsync(project,scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(actor.Id); ResetHistory(); RefreshHierarchy(actor.Id);
        var baseline=_currentScene;
        byte[] before=File.ReadAllBytes(scene.SceneFilePath);
        T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task<AnimationTransitionsWindow> Open()
        {
            if(!AnimationTransitionsBoard.IsEnabled) throw new Exception("Routing board unavailable");
            AnimationTransitionsBoard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100;i++)
            {
                if(OwnedWindows.OfType<AnimationTransitionsWindow>().FirstOrDefault(w=>w.IsVisible) is {} board) return board;
                await Task.Delay(20);
            }
            throw new Exception("Routing board did not open");
        }
        void Click(AnimationTransitionsWindow w,string name)
        {
            var button=Find<Button>(w,name); if(!button.IsEnabled) throw new Exception("Routing action disabled "+name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task Edit(AnimationTransitionsWindow board)
        {
            if(Find<TextBlock>(board,"AnimationBoardArrow0").Text!="→"||Find<TextBlock>(board,"AnimationBoardArrow3").Text!="⇢"||
                Find<Button>(board,"AnimationBoardApply").IsEnabled||Find<TextBlock>(board,"AnimationBoardCycles").IsVisible)
                throw new Exception("Routing board initial state or dormant link");
            Click(board,"AnimationBoardDestination0"); // navigate from A to B
            var combo=Find<ComboBox>(board,"AnimationBoardTarget");
            if(combo.Items.Count!=4) throw new Exception("Self-link was offered");
            combo.SelectedItem=combo.Items.Cast<object>().Single(x=>x.ToString()=="A");
            Click(board,"AnimationBoardLink"); await Task.Delay(25);
            if(!Find<TextBlock>(board,"AnimationBoardCycles").IsVisible||Find<TextBlock>(board,"AnimationBoardArrow1").Text!="→"||
                !Find<TextBlock>(board,"AnimationBoardSourceLabel0").Text!.Contains("↻")||
                !Find<TextBlock>(board,"AnimationBoardSourceLabel1").Text!.Contains("↻")||
                Find<TextBlock>(board,"AnimationBoardSourceLabel2").Text!.Contains("↻"))
                throw new Exception("Active cycle not displayed");
            Click(board,"AnimationBoardUndo"); await Task.Delay(25);
            if(Find<TextBlock>(board,"AnimationBoardCycles").IsVisible||Find<Button>(board,"AnimationBoardApply").IsEnabled)
                throw new Exception("Routing local undo");
            Click(board,"AnimationBoardRedo"); await Task.Delay(25);
            Click(board,"AnimationBoardMoving"); Click(board,"AnimationBoardSource2"); Click(board,"AnimationBoardInitial");
            if(!Find<Button>(board,"AnimationBoardApply").IsEnabled) throw new Exception("Routing Apply unavailable");
        }
        var board=await Open(); await Edit(board); await Task.Delay(60);
        CaptureTestWindow(board,"animation-transitions");
        Click(board,"AnimationBoardCancel"); await Task.Delay(50);
        if(!ReferenceEquals(baseline,_currentScene)||!before.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||UndoMenu.IsEnabled)
            throw new Exception("Routing cancel persisted draft");
        board=await Open(); await Edit(board); Click(board,"AnimationBoardApply"); await Task.Delay(80);
        SceneAnimationLibrary Current()=>SceneAnimationLibrary.Read(_currentScene!.Entities.Single())!;
        if(Current().DefaultId!=c||Current().MovingId!=b||Current().Find(b)!.NextId!=a||
            !Current().Find(a)!.Clip.SameAuthoredClip(clip)||!UndoMenu.IsEnabled)
            throw new Exception("Routing commit changed content or lost roles");
        if(!before.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))) throw new Exception("Routing automatically saved file");
        MoveHistory(false);
        if(Current().DefaultId!=a||Current().MovingId is not null||Current().Find(b)!.NextId.HasValue||UndoMenu.IsEnabled)
            throw new Exception("Routing edits not a single undo");
        MoveHistory(true);
        if(Current().DefaultId!=c||Current().MovingId!=b||Current().Find(b)!.NextId!=a) throw new Exception("Routing scene redo");
        if(!await SaveCurrentAsync()) throw new Exception("Routing save");
        var reloaded=SceneAnimationLibrary.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single())!;
        if(reloaded.DefaultId!=c||reloaded.MovingId!=b||reloaded.Find(b)!.NextId!=a||
            reloaded.Find(loop)!.NextId!=b||!reloaded.Find(a)!.Clip.SameAuthoredClip(clip))
            throw new Exception("Routing persisted identities or markers");
        _fixedObjects.Add(actor.Id); RefreshAnimationInspector(_currentScene!.Entities.Single());
        board=await Open();
        try
        {
            Click(board,"AnimationBoardSource0");
            foreach(string name in new[]{"AnimationBoardLink","AnimationBoardInitial","AnimationBoardMoving","AnimationBoardUndo","AnimationBoardRedo","AnimationBoardApply"})
                if(Find<Button>(board,name).IsEnabled) throw new Exception("Locked routing mutation "+name);
        }
        finally {Click(board,"AnimationBoardCancel");await Task.Delay(25);_fixedObjects.Remove(actor.Id);}
    }

    /// <summary>Creates and runs the localized decoration template without modifying the bundled robot demo.</summary>
    private async Task VerifyDecorExampleAsync(DirectoryInfo root)
    {
        var source = Path.GetFullPath("samples/2D-Demo");
        var sourceScene = Path.Combine(source, "Scenes", "Main.forgeScene");
        byte[] original = File.ReadAllBytes(sourceScene);
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Живой декор", source, decorExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var spin = scene.Entities.Single(e => SceneDecorBehaviour.Read(e)?.Mode == "rotate");
        var bob = scene.Entities.Single(e => SceneDecorBehaviour.Read(e)?.Mode == "bob");
        var orbiter = scene.Entities.Single(e => SceneDecorBehaviour.Read(e)?.Mode == "orbit");
        var mover = scene.Entities.Single(e => SceneDecorBehaviour.Read(e)?.Mode == "input_move");
        var player = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        if (SceneBox2D.Read(mover) is not null || SceneBox2D.Read(orbiter) is not null || SceneBox2D.Read(spin) is not null || SceneBox2D.Read(bob) is not null || SceneBox2D.Read(player) is null ||
            !original.SequenceEqual(File.ReadAllBytes(sourceScene)) || SceneCamera.Read(scene).Target != player.Id)
            throw new Exception("Decoration template data or source isolation");
        var prefab = await _projectService.InstantiatePrefabAsync(project, "BobbingCrystal.forgePrefab");
        if (prefab.Id == bob.Id || SceneDecorBehaviour.Read(prefab) != SceneDecorBehaviour.Read(bob) || SceneBox2D.Read(prefab) != null)
            throw new Exception("Decoration template prefab");
        var movementPrefab = await _projectService.InstantiatePrefabAsync(project, "MovingCrystal.forgePrefab");
        if (movementPrefab.Id == mover.Id || SceneDecorBehaviour.Read(movementPrefab) != SceneDecorBehaviour.Read(mover))
            throw new Exception("Movement decoration prefab");
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        if (!File.ReadAllText(Path.Combine(directory, "README.md")).Contains("F10"))
            throw new Exception("Decoration tutorial instructions missing");
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, player, ScenePlayer.Read(scene).Speed, "WASD");
        world.SetPaused(true);
        for (int tick = 0; tick < 15; tick++) world.Step();
        var state = world.CaptureSnapshot();
        if (world.BehaviourCount != 4 || world.DrainBehaviourDiagnostics().Length != 0 ||
            Math.Abs(state.Single(e => e.Id == spin.Id).Transform.RotationDegrees - 22.5) > .001 ||
            Math.Abs(state.Single(e => e.Id == bob.Id).Transform.PositionY - (-46)) > .001 ||
            Math.Abs(state.Single(e => e.Id == orbiter.Id).Transform.PositionX - 105 * Math.Cos(-3 * Math.PI / 8)) > .001 ||
            Math.Abs(state.Single(e => e.Id == orbiter.Id).Transform.PositionY - 105 * Math.Sin(-3 * Math.PI / 8)) > .001 ||
            ForgeSceneTransform2D.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single(e => e.Id == bob.Id)).PositionY != -70)
            throw new Exception("Decoration template did not simulate or modified authored scene");
        var baseline = state.Single(e => e.Id == mover.Id).Transform;
        world.SetPreviewFocus(true);
        world.SetMovementKey(3, true); // configured right
        for (int tick = 0; tick < 10; tick++) world.Step();
        var moved = world.CaptureSnapshot().Single(e => e.Id == mover.Id).Transform;
        if (Math.Abs(moved.PositionX - baseline.PositionX - 15) > .001 ||
            moved.PositionY != baseline.PositionY || world.DrainBehaviourDiagnostics().Length != 0)
            throw new Exception("C# movement did not read native held input");
        world.SetPreviewFocus(false); // focus loss must invalidate input even during pause
        world.Step();
        var stopped = world.CaptureSnapshot().Single(e => e.Id == mover.Id).Transform;
        if (stopped != moved || ForgeSceneTransform2D.Read(mover).PositionX != 70)
            throw new Exception("Focus loss failed to stop movement or edited authored scene");
    }

    /// <summary>Checks independent new projects from both bundled examples without changing original files.</summary>
    private async Task VerifyTemplateCopiesAsync(DirectoryInfo root)
    {
        foreach (var template in new[] { "2D-Demo", "Adventure" })
        {
            var directory = Path.GetFullPath(Path.Combine("samples", template));
            var source = await _projectService.OpenAsync(Path.Combine(directory, "Project.forgeproj"));
            var original = Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                .ToDictionary(path => path, File.ReadAllBytes);
            var project = await _projectService.CreateFromTemplateAsync(root.FullName, template + " copy", directory);
            var scenes = await _projectService.LoadSceneCatalogAsync(project);
            var sourceScenes = await _projectService.LoadSceneCatalogAsync(source);
            if (source.ProjectId == project.ProjectId || project.Name != template + " copy" ||
                source.DefaultScene != project.DefaultScene ||
                !scenes.Select(scene => scene.SceneId).SequenceEqual(sourceScenes.Select(scene => scene.SceneId)) ||
                !original.All(pair => pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))) ||
                !_projectService.ListPrefabFiles(source).SequenceEqual(_projectService.ListPrefabFiles(project)))
                throw new Exception("Template project isolation " + template);
            ProjectService.ValidateSceneTransitions(scenes);
            var originalGraphs = await ProjectService.LoadSceneGraphsAsync(source, sourceScenes);
            var copiedGraphs = await ProjectService.LoadSceneGraphsAsync(project, scenes);
            if (originalGraphs.Count != copiedGraphs.Count ||
                originalGraphs.Any(pair => !copiedGraphs.TryGetValue(pair.Key, out var copy) || copy.Digest != pair.Value.Digest))
                throw new Exception("Template graph isolation");
            try
            {
                _ = await _projectService.CreateFromTemplateAsync(root.FullName, project.Name, directory);
                throw new Exception("Template overwrote existing project");
            }
            catch (IOException) { }
        }
    }

    /// <summary>Opens a fresh copy of the bundled editable example and checks the combined preview workflow.</summary>
    /// <summary>Exercises the graph draft, two branch paths, undo and actual visual-editor save.</summary>
    /// <summary>Measured graph layout and insertion avoid card overlap even with comments and different dimensions.</summary>
    private async Task VerifyGraphMeasuredLayoutAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph measured layout");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create("Measured cards",[]);
        Guid start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        Guid end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid timer=draft.AddNode(GraphNodeTypes.Timer,0,0);
        draft.SetProperties(timer,"",null,2,repeat:true);
        Guid second=draft.AddNode(GraphNodeTypes.Message,0,0);
        draft.Connect(timer,"out",second);draft.Connect(second,"out",end);
        draft.SetNodeNote(message,string.Join(" ",Enumerable.Repeat("Подробный комментарий",15)));
        foreach(var node in draft.Document.Nodes)draft.Move(node.Id,20,20);
        var overlapping=draft.Document;
        var sizes=new Dictionary<Guid,(double Width,double Height)>
        {
            [start]=(400,220),[message]=(780,460),[end]=(260,190),[timer]=(220,800),[second]=(480,320)
        };
        bool Clear(Rect[] bounds)=>bounds.SelectMany((a,i)=>bounds.Skip(i+1).Select(a.Intersects)).All(overlap=>!overlap);
        if(!draft.Arrange(sizes))throw new Exception("Measured arrangement did not change");
        var arranged=draft.Document;
        Rect[] measured=arranged.Nodes.Select(n=>new Rect(n.Position.X,n.Position.Y,sizes[n.Id].Width,sizes[n.Id].Height)).ToArray();
        if(!Clear(measured)||draft.Arrange(sizes)||
            !GraphJson.Serialize(arranged with {Nodes=arranged.Nodes.Select(n=>n with {Position=overlapping.Nodes.Single(o=>o.Id==n.Id).Position}).ToArray()}).SequenceEqual(GraphJson.Serialize(overlapping)))
            throw new Exception("Measured layout overlap, idempotency or authored data");
        draft.Undo(false);if(!ReferenceEquals(draft.Document,overlapping))throw new Exception("Measured layout undo");
        var extreme=sizes.ToDictionary(p=>p.Key,p=>(Width:100000d,Height:100000d));
        try {draft.Arrange(extreme);throw new Exception("Out-of-bounds layout accepted");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(draft.Document,overlapping))throw new Exception("Oversized layout changed draft");
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,overlapping,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
        Rect[] Cards()=>dialog.GetVisualDescendants().OfType<Border>().Where(b=>b.Tag is Guid)
            .Select(b=>new Rect(Canvas.GetLeft(b),Canvas.GetTop(b),b.Width,b.Height)).ToArray();
        try
        {
            await Task.Delay(100);
            if(Cards().Length!=5||Clear(Cards()))throw new Exception("Overlapping fixture not displayed");
            Find<Button>("GraphArrangeButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(90);
            if(Cards().Length!=5||!Clear(Cards()))throw new Exception("Measured GUI cards overlap");
            Find<Button>("GraphArrangeButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
            if(!Clear(Cards()))throw new Exception("Second layout overlaps");
            Find<TextBox>("FindGraphNodeText").Text=message.ToString("D");await Task.Delay(70);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
            Action("GraphDuplicateNode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
            if(Cards().Length!=6||!Clear(Cards()))throw new Exception("Duplicate measured card overlap");
            Find<TextBox>("GraphPaletteSearch").Text=GraphNodeTypes.Message;await Task.Delay(70);
            Find<Button>("GraphPaletteAdd").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
            if(Cards().Length!=7||!Clear(Cards()))throw new Exception("Palette insertion overlapped card");
            Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Cards().Length!=5||!Clear(Cards()))throw new Exception("Insertion undo lost layout");
            CaptureTestWindow(dialog,"graph-measured-layout");
            Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
            if(Cards().Length!=5||Clear(Cards()))throw new Exception("Arrange was not one undo step");
        }
        finally {dialog.Close(false);await opened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=saved.Digest)
            throw new Exception("Cancelled layout wrote graph");
    }

    /// <summary>Editor-only annotations are durable, undoable and searchable without changing runtime graph behavior.</summary>
    private async Task VerifyGraphNodeNotesAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph comments");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var original=SceneGraphDraft.Create("Graph notes",[]).Document with
        {
            Metadata=JsonSerializer.SerializeToElement(new {custom_extension=new {keep="untouched",count=4}})
        };
        var draft=new SceneGraphDraft(original,[]);
        Guid start=original.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid message=original.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        string note="Проверка комментария\nвторая строка";
        var before=GraphCompiler.Compile(original).Instantiate().Start();
        draft.SetNodeNote(message,"  "+note.Replace("\n","\r\n")+"  ");
        var annotated=draft.Document;
        var roundTrip=GraphJson.Parse(GraphJson.Serialize(annotated));
        var after=GraphCompiler.Compile(roundTrip).Instantiate().Start();
        if(draft.NodeNote(message)!=note || GraphNodeNotes.Read(roundTrip)![message]!=note ||
            before.Message!=after.Message || !before.Trace.SequenceEqual(after.Trace) || !before.Commands.SequenceEqual(after.Commands) ||
            roundTrip.Metadata!.Value.GetProperty("custom_extension").GetProperty("keep").GetString()!="untouched")
            throw new Exception("Graph comment normalized roundtrip or execution changed");
        draft.SetNodeNote(message,note);
        if(!ReferenceEquals(annotated,draft.Document))throw new Exception("Identical comment recorded undo");
        draft.Undo(false);if(!ReferenceEquals(original,draft.Document)||draft.NodeNote(message) is not null)throw new Exception("Comment undo");
        draft.Undo(true);if(!ReferenceEquals(annotated,draft.Document)||draft.NodeNote(message)!=note)throw new Exception("Comment redo");
        Guid clone=draft.Duplicate(message,600,300);
        if(draft.NodeNote(clone)!=note||draft.NodeNote(message)!=note)throw new Exception("Comment duplicate");
        draft.Remove(clone);
        if(draft.NodeNote(clone) is not null||draft.NodeNote(message)!=note)throw new Exception("Removed node left comment");
        draft.Undo(false);
        if(draft.NodeNote(clone)!=note||draft.Find(clone) is null)throw new Exception("Delete comment undo");
        draft.Undo(false);
        if(!ReferenceEquals(annotated,draft.Document))throw new Exception("Duplicate comment undo");
        foreach(string invalid in new[]{new string('x',GraphNodeNotes.MaxLength+1),"unsafe\u0001control"})
        {
            try {draft.SetNodeNote(message,invalid);throw new Exception("Invalid comment accepted");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(annotated,draft.Document))throw new Exception("Invalid comment changed draft");
        }
        draft.SetNodeNote(message,"  ");
        if(draft.NodeNote(message) is not null||draft.Document.Metadata!.Value.TryGetProperty(GraphNodeNotes.Key,out _)||
            draft.Document.Metadata.Value.GetProperty("custom_extension").GetProperty("count").GetInt32()!=4)
            throw new Exception("Clearing comment damaged unrelated metadata");
        var malformed=original with {Metadata=JsonSerializer.SerializeToElement(new {editor_node_notes=new {wrong=23},keep=42})};
        var protectedDraft=new SceneGraphDraft(malformed,[]);
        if(protectedDraft.NotesEditable)throw new Exception("Malformed reserved notes editable");
        try {protectedDraft.SetNodeNote(message,"new");throw new Exception("Malformed comments overwritten");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(protectedDraft.Document,malformed))throw new Exception("Malformed metadata changed");
        // Editing regular graph values remains possible, without silently discarding the malformed reserved field.
        protectedDraft.Move(message,555,100);
        if(protectedDraft.Document.Metadata!.Value.GetProperty("keep").GetInt32()!=42||
            protectedDraft.Document.Metadata.Value.GetProperty(GraphNodeNotes.Key).GetProperty("wrong").GetInt32()!=23)
            throw new Exception("Opaque metadata lost");
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,original,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        async Task Edit(bool save)
        {
            var dialog=new GraphEditorWindow(project,scene,source);
            var opened=dialog.ShowDialog<bool>(this);
            T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            try
            {
                await Task.Delay(100);
                Find<TextBox>("FindGraphNodeText").Text=start.ToString("D");await Task.Delay(70);
                Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
                Find<Expander>("GraphNodeNoteExpander").IsExpanded=true;await Task.Delay(70);
                Find<TextBox>("GraphNodeNoteInput").Text=note;
                Find<Button>("GraphNodeNoteApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
                if(Find<TextBox>("GraphNodeNoteInput").Text!=note||
                   !dialog.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.Contains("✎ Проверка комментария")==true))
                    throw new Exception("Graph comment card or editor");
                Find<TextBox>("FindGraphNodeText").Text="вторая строка";await Task.Delay(70);
                if(Find<ComboBox>("FindGraphNodeResults").Items.Count!=1)throw new Exception("Full comment search");
                Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
                Action("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
                if(Find<ComboBox>("FindGraphNodeResults").Items.Count!=0)throw new Exception("Undo comment search");
                Action("GraphRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
                if(Find<ComboBox>("FindGraphNodeResults").Items.Count!=1||Find<TextBox>("GraphNodeNoteInput").Text!=note)
                    throw new Exception("Redo comment search");
                CaptureTestWindow(dialog,"graph-node-comment");
                if(save)
                {
                    Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Graph comment save");
                }
            }
            finally {if(dialog.IsVisible)dialog.Close(false);await opened;}
        }
        await Edit(false);
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=saved.Digest)
            throw new Exception("Cancelled graph comment changed disk");
        await Edit(true);
        var reloaded=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Graph comment load");
        if(GraphNodeNotes.Read(reloaded.Document)![start]!=note||
            reloaded.Compiled.Instantiate().Start().Message!=before.Message)throw new Exception("Saved comment or runtime");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Graph comments copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Graph comment copy");
        if(GraphNodeNotes.Read(copied.Document)![start]!=note||copied.Document.GraphId==reloaded.Document.GraphId||
            copied.Document.Metadata!.Value.GetProperty("custom_extension").GetProperty("count").GetInt32()!=4)
            throw new Exception("Scene copy comment");
    }

    /// <summary>Author, rename, retarget, save and execute reusable local logic through the actual editor.</summary>
    private async Task VerifyGraphFunctionsAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph functions");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create("Functions",[]);
        var original=draft.Document;
        Guid entry=draft.AddFunction("Повторяемая",40,450,680);
        var first=draft.LocalFunctions().Single();
        Guid exit=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction).Id;
        if(first.EntryNodeId!=entry || draft.CanRemove(entry) || draft.CanDuplicate(entry))
            throw new Exception("Function entry ownership");
        draft.Undo(false);if(!ReferenceEquals(draft.Document,original))throw new Exception("Atomic function creation");
        draft.Undo(true);if(draft.LocalFunctions().Single()!=first||draft.Find(exit) is null)throw new Exception("Function redo identity");
        Guid count=draft.AddVariable("Counter",0);
        Guid add=draft.AddNode(GraphNodeTypes.AddInt,350,450);
        draft.SetProperties(add,"",count,3);
        draft.Connect(entry,"out",add);draft.Connect(add,"out",exit);
        Guid start=original.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid message=original.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        Guid a=draft.AddNode(GraphNodeTypes.CallFunction,350,50),b=draft.AddNode(GraphNodeTypes.CallFunction,680,50);
        draft.Connect(start,"out",a);draft.Connect(a,"out",b);draft.Connect(b,"out",message);
        draft.SetNodeNote(add,"Общий счётчик");
        var before=draft.Document;
        try {draft.RemoveFunction(first.Id);throw new Exception("Referenced function removed");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(before,draft.Document))throw new Exception("Refused removal mutated source");
        draft.RenameFunction(first.Id,"Общая");
        var instance=draft.Compile().Instantiate();instance.Start();
        if(instance.ReadInt(count)!=6 || SceneGraphDraft.ReadId(draft.Find(a)!,"function_id")!=first.Id)
            throw new Exception("Function rename or repeated call");
        var beforeRemoval=draft.Document;
        draft.Remove(a); draft.Remove(b);draft.Connect(start,"out",message);
        var detached=draft.Document;
        draft.RemoveFunction(first.Id);
        if(draft.LocalFunctions().Length!=0||draft.Find(entry) is not null||draft.Find(add) is not null||draft.NodeNote(add) is not null)
            throw new Exception("Function body removal");
        draft.Undo(false);if(!ReferenceEquals(draft.Document,detached)||draft.NodeNote(add)!="Общий счётчик")
            throw new Exception("Function removal undo");
        for(int i=0;i<3;i++)draft.Undo(false);
        if(!ReferenceEquals(draft.Document,beforeRemoval))throw new Exception("Restore caller");
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(x=>x.Content?.ToString()==EditorLocalization.Get(key));
        try
        {
            await Task.Delay(100);
            Find<TextBox>("GraphPaletteSearch").Text=GraphNodeTypes.FunctionEntry;await Task.Delay(70);
            if(Find<ComboBox>("GraphPaletteType").Items.Count!=1)throw new Exception("Function entry palette");
            Find<Button>("GraphPaletteAdd").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            Find<TextBox>("GraphFunctionName").Text="Вторая";
            Find<Button>("GraphFunctionRename").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<TextBox>("GraphFunctionName").Text!="Вторая")throw new Exception("Function inspector rename");
            Find<TextBox>("FindGraphNodeText").Text=b.ToString("D");await Task.Delay(70);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var target=Find<ComboBox>("GraphFunctionTarget");
            if(target.Items.Count!=2||target.SelectedItem?.ToString()!="Общая")throw new Exception("Function call picker");
            target.SelectedIndex=1;
            Find<Button>("GraphFunctionApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<ComboBox>("GraphFunctionTarget").SelectedItem?.ToString()!="Вторая")throw new Exception("Call retarget");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Function save");
        }
        finally {if(dialog.IsVisible)dialog.Close(false);await opened;}
        var loaded=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Load function graph");
        var loadedDraft=new SceneGraphDraft(loaded.Document,[]);
        var second=loadedDraft.LocalFunctions().Single(f=>f.Name=="Вторая");
        if(SceneGraphDraft.ReadId(loadedDraft.Find(b)!,"function_id")!=second.Id||loaded.Digest==saved.Digest)
            throw new Exception("Saved call selection");
        instance=loaded.Compiled.Instantiate();var execution=instance.Start();
        if(instance.ReadInt(count)!=3||execution.Trace.Count(id=>id==entry)!=1||!execution.Trace.Contains(second.EntryNodeId))
            throw new Exception("Saved local function runtime");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Function copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Copied function source");
        instance=copied.Compiled.Instantiate();instance.Start();
        if(instance.ReadInt(count)!=3||copied.Document.GraphId==loaded.Document.GraphId)
            throw new Exception("Scene copy function identity");
        using var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,null,1,
            SceneMovementKeys.Default,graph:loaded.Compiled);
        if(world.InspectLogic()!.Variables.Single(v=>v.Id==count).Value!=3)
            throw new Exception("F5 function execution");
    }

    /// <summary>Extract a reusable sequence without altering its authored actions or external callers.</summary>
    private async Task VerifyGraphFunctionWorkflowAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph extraction");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create("Extract",[]);
        Guid count=draft.AddVariable("Counter",0);
        Guid first=draft.AddNode(GraphNodeTypes.AddInt,350,50),last=draft.AddNode(GraphNodeTypes.MultiplyInt,680,50);
        draft.SetProperties(first,"",count,2);draft.SetProperties(last,"",count,5);
        draft.SetNodeNote(first,"Существующий комментарий");
        Guid start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        draft.Connect(start,"out",first);draft.Connect(first,"out",last);draft.Connect(last,"out",message);
        Guid key=draft.AddNode(GraphNodeTypes.KeyDown,40,400);
        draft.SetProperties(key,"A",null,0);draft.Connect(key,"out",first);
        var original=draft.Document;
        var originalInstance=draft.Compile().Instantiate();
        var originalResult=originalInstance.Start();
        var join=new SceneGraphDraft(original,[]);
        join.Connect(key,"out",last);
        if(!join.ExtractableChain(first).Select(n=>n.Id).SequenceEqual(new[]{first}))
            throw new Exception("Extraction crossed an external input");
        var blocked=join.Document;
        GraphPosition P(double x,double y)=>new(){X=x,Y=y};
        var positions=new Dictionary<Guid,GraphPosition>{{first,P(400,750)},{last,P(750,750)}};
        try {join.ExtractFunction(first,last,"Unsafe",P(40,750),P(1100,750),positions);throw new Exception("Shared chain extracted");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(join.Document,blocked))throw new Exception("Refused extraction mutated draft");
        Guid call=draft.ExtractFunction(first,last,"Общие действия",P(40,750),P(1100,750),positions);
        var extracted=draft.Document;
        var declaration=draft.LocalFunctions().Single();
        var resultInstance=draft.Compile().Instantiate();
        var result=resultInstance.Start();
        if(resultInstance.ReadInt(count)!=10||originalInstance.ReadInt(count)!=10||result.Message!=originalResult.Message||
            !result.Commands.SequenceEqual(originalResult.Commands)||
            !result.Trace.Where(id=>original.Nodes.Any(n=>n.Id==id)).SequenceEqual(originalResult.Trace)||
            extracted.Connections.Count(e=>e.ToNodeId==call)!=2||draft.NodeNote(first)!="Существующий комментарий"||
            SceneGraphDraft.ReadId(draft.Find(call)!,"function_id")!=declaration.Id)
            throw new Exception("Extraction changed authored behaviour or references");
        draft.Undo(false);if(!ReferenceEquals(original,draft.Document))throw new Exception("Extraction must be atomic undo");
        draft.Undo(true);if(!ReferenceEquals(extracted,draft.Document))throw new Exception("Extraction redo");
        draft.Undo(false);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,original,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(x=>x.Content?.ToString()==EditorLocalization.Get(key));
        try
        {
            await Task.Delay(100);
            Find<TextBox>("FindGraphNodeText").Text=first.ToString("D");await Task.Delay(70);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            Find<Expander>("GraphExtractExpander").IsExpanded=true;await Task.Delay(100);
            var choices=Find<ComboBox>("GraphExtractLast");
            if(choices.Items.Count!=3)throw new Exception("Expected three eligible terminal nodes");
            choices.SelectedIndex=1;Find<TextBox>("GraphExtractName").Text="Общие действия";
            Find<Button>("GraphExtractApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<ComboBox>("GraphFunctionTarget").SelectedItem?.ToString()!="Общие действия")
                throw new Exception("Extracted call inspector");
            Find<Button>("GraphFunctionGoDefinition").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<TextBox>("GraphFunctionName").Text!="Общие действия"||Find<ComboBox>("GraphFunctionCallSites").Items.Count!=1)
                throw new Exception("Definition and usages navigation");
            Find<Button>("GraphFunctionGoCall").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<ComboBox>("GraphFunctionTarget").SelectedItem?.ToString()!="Общие действия")
                throw new Exception("Navigate to caller");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Extracted function save");
        }
        finally{if(dialog.IsVisible)dialog.Close(false);await opened;}
        var loaded=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Extracted reload");
        var persisted=new SceneGraphDraft(loaded.Document,[]);
        resultInstance=loaded.Compiled.Instantiate();result=resultInstance.Start();
        if(loaded.Digest==saved.Digest||persisted.LocalFunctions().Length!=1||resultInstance.ReadInt(count)!=10||
            persisted.NodeNote(first)!="Существующий комментарий"||
            !result.Trace.Where(id=>original.Nodes.Any(n=>n.Id==id)).SequenceEqual(originalResult.Trace))
            throw new Exception("Persisted extraction behaviour");
    }

    /// <summary>Author typed local parameters, bind a literal/result in the GUI, and execute the saved graph.</summary>
    private async Task VerifyGraphFunctionParametersAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph typed functions");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create("Typed functions",[]);
        Guid count=draft.AddVariable("Counter",0);
        Guid entry=draft.AddFunction("Вычисление",40,450,900);
        var function=draft.LocalFunctions().Single();
        Guid input=draft.AddFunctionParameter(function.Id,false,"Количество",2);
        Guid output=draft.AddFunctionParameter(function.Id,true,"Итог",1);
        Guid exit=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction).Id;
        Guid add=draft.AddNode(GraphNodeTypes.AddInt,350,450);
        draft.Connect(entry,"out",add);draft.Connect(add,"out",exit);
        draft.SetProperties(add,"",output,0,operandVariable:input);
        Guid start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        Guid call=draft.AddNode(GraphNodeTypes.CallFunction,350,50);
        draft.Connect(start,"out",call);draft.Connect(call,"out",message);
        if(draft.VariablesForNode(add).Length!=3||draft.VariablesForNode(call).Length!=1)
            throw new Exception("Editor parameter visibility");
        var before=draft.Document;
        try{draft.RemoveFunctionParameter(function.Id,input);throw new Exception("Referenced parameter removed");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(before,draft.Document))throw new Exception("Parameter removal changed graph");
        draft.SetFunctionCall(call,function.Id,new Dictionary<Guid,JsonElement>(),new Dictionary<Guid,Guid>{{output,count}});
        var runtime=draft.Compile().Instantiate();runtime.Start();
        if(runtime.ReadInt(count)!=3)throw new Exception("Default argument or output");
        try{draft.RemoveVariable(count);throw new Exception("Bound result variable removed");}
        catch(InvalidOperationException){}
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(x=>x.Content?.ToString()==EditorLocalization.Get(key));
        try
        {
            await Task.Delay(100);
            Find<TextBox>("FindGraphNodeText").Text=entry.ToString("D");await Task.Delay(70);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            Find<TextBox>("GraphParameterNameInput0").Text="Число";
            Find<TextBox>("GraphParameterDefaultInput0").Text="4";
            Find<Button>("GraphParameterApplyInput0").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<TextBox>("GraphParameterNameInput0").Text!="Число")throw new Exception("Parameter name editor");
            Find<TextBox>("FindGraphNodeText").Text=add.ToString("D");await Task.Delay(70);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<TextBlock>("GraphFunctionOwner").Text!=EditorLocalization.Format("GraphFunctionOwner",function.Name))
                throw new Exception("Body node owner not shown");
            var entryCard=dialog.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==entry);
            var startCard=dialog.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==start);
            if(entryCard.BorderBrush is not Avalonia.Media.ISolidColorBrush scopeBrush||scopeBrush.Color!=Avalonia.Media.Colors.MediumPurple||
                startCard.BorderBrush is not Avalonia.Media.ISolidColorBrush eventBrush||eventBrush.Color!=Avalonia.Media.Colors.SlateGray)
                throw new Exception("Structural body highlight included unrelated event or missed entry");
            Find<Button>("GraphFunctionGoOwner").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
            if(Find<TextBox>("GraphFunctionName").Text!=function.Name)throw new Exception("Go to owning function");
            Find<TextBox>("FindGraphNodeText").Text=call.ToString("D");await Task.Delay(70);
            Action("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var choice=Find<ComboBox>("GraphCallInput0");
            if(choice.Items.Count!=3||Find<ComboBox>("GraphCallOutput0").SelectedItem?.ToString()!="Counter")
                throw new Exception("Typed call picker or restored output binding");
            choice.SelectedIndex=1;Find<TextBox>("GraphCallLiteral0").Text="12";
            Find<Button>("GraphFunctionApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(Find<TextBox>("GraphCallLiteral0").Text!="12")throw new Exception("Literal binding not retained");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Typed function save");
        }
        finally{if(dialog.IsVisible)dialog.Close(false);await opened;}
        var loaded=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Typed graph load");
        var reopened=new SceneGraphDraft(loaded.Document,[]);
        runtime=loaded.Compiled.Instantiate();runtime.Start();
        if(loaded.Digest==saved.Digest||runtime.ReadInt(count)!=13||runtime.TryReadInt(input,out _)||
            reopened.LocalFunctions().Single().Inputs.Single().Name!="Число")throw new Exception("Typed graph persisted execution");
        using var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,null,1,
            SceneMovementKeys.Default,graph:loaded.Compiled);
        if(world.InspectLogic()!.Variables.Single(v=>v.Id==count).Value!=13)
            throw new Exception("F5 typed function execution");
    }

    /// <summary>Copy a portable function closure between scenes, preserving source and remapping every local identity.</summary>
    private async Task VerifyGraphFunctionLibraryAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph project function library");
        var sourceScene=await _projectService.LoadMainSceneAsync(project);
        var targetScene=await _projectService.CreateSceneAsync(project,"Destination");
        var source=SceneGraphDraft.Create("Portable library",[]);
        Guid fEntry=source.AddFunction("Удвоить результат",40,450,1050);
        var f=source.LocalFunctions().Single();
        Guid fExit=source.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction).Id;
        Guid fIn=source.AddFunctionParameter(f.Id,false,"Число",0),fOut=source.AddFunctionParameter(f.Id,true,"Итог",0);
        Guid gEntry=source.AddFunction("Прибавить единицу",40,850,680);
        var g=source.LocalFunctions().Single(x=>x.EntryNodeId==gEntry);
        Guid gExit=source.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction&&n.Id!=fExit).Id;
        Guid gIn=source.AddFunctionParameter(g.Id,false,"Число",0),gOut=source.AddFunctionParameter(g.Id,true,"Итог",1);
        Guid gAdd=source.AddNode(GraphNodeTypes.AddInt,350,850);
        source.Connect(gEntry,"out",gAdd);source.Connect(gAdd,"out",gExit);
        source.SetProperties(gAdd,"",gOut,0,operandVariable:gIn);
        source.SetNodeNote(gAdd,"Сохранить пояснение");
        Guid call=source.AddNode(GraphNodeTypes.CallFunction,350,450),multiply=source.AddNode(GraphNodeTypes.MultiplyInt,720,450);
        source.Connect(fEntry,"out",call);source.Connect(call,"out",multiply);source.Connect(multiply,"out",fExit);
        source.SetFunctionCall(call,g.Id,new Dictionary<Guid,JsonElement>{{gIn,JsonSerializer.SerializeToElement(fIn)}},
            new Dictionary<Guid,Guid>{{gOut,fOut}});
        source.SetProperties(multiply,"",fOut,2);
        Guid global=source.AddVariable("Outside",0);
        Guid externalEntry=source.AddFunction("Внешнее состояние",40,1250,680);
        var external=source.LocalFunctions().Single(x=>x.EntryNodeId==externalEntry);
        Guid externalExit=source.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction&&n.Id!=fExit&&n.Id!=gExit).Id;
        Guid externalAdd=source.AddNode(GraphNodeTypes.AddInt,350,1250);
        source.Connect(externalEntry,"out",externalAdd);source.Connect(externalAdd,"out",externalExit);
        source.SetProperties(externalAdd,"",global,1);
        source.Compile();
        var undocumented=source.Document;
        source.SetFunctionDescription(f.Id,"  Уникальная формула для проверки поиска  ");
        var documented=source.Document;
        if(source.LocalFunctions().Single(x=>x.Id==f.Id).Description!="Уникальная формула для проверки поиска")
            throw new Exception("Function description not normalized");
        source.Undo(false);if(!ReferenceEquals(source.Document,undocumented))throw new Exception("Function description undo");
        source.Undo(true);if(!ReferenceEquals(source.Document,documented))throw new Exception("Function description redo");
        try{source.SetFunctionDescription(f.Id,new string('x',513));throw new Exception("Oversized description accepted");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(source.Document,documented))throw new Exception("Invalid description modified source");
        var package=GraphFunctionPackage.Capture(source.Document,f.Id);
        if(package.Functions.Length!=2||package.Nodes.Length!=7||package.Notes[gAdd]!="Сохранить пояснение")
            throw new Exception("Portable closure dependencies or notes");
        var tested=package.RunTest(new Dictionary<Guid,int>{{fIn,5}});
        if(tested.FunctionCalls.Length!=2||tested.FunctionCalls[0].Outputs.Single().Value!=12||
            package.RunTest(new Dictionary<Guid,int>()).FunctionCalls[0].Outputs.Single().Value!=2||tested.Commands.Length!=0)
            throw new Exception("Isolated portable function test");
        try{package.RunTest(new Dictionary<Guid,int>{{Guid.NewGuid(),1}});throw new Exception("Unknown test input accepted");}
        catch(InvalidDataException){}
        var divide=package with {Nodes=package.Nodes.Select(n=>n.Id==gAdd?n with {NodeTypeId=GraphNodeTypes.DivideInt,
            Ports=GraphNodeTypes.Ports(GraphNodeTypes.DivideInt)}:n).ToArray()};
        try{divide.RunTest(new Dictionary<Guid,int>());throw new Exception("Isolated test swallowed divide-by-zero");}
        catch(GraphDiagnosticException error) when(error.Code=="GRAPH_DIVIDE_ZERO"){}
        if(divide.RunTest(new Dictionary<Guid,int>{{fIn,1}}).FunctionCalls[0].Outputs.Single().Value!=2)
            throw new Exception("Isolated test did not reset after fault");
        try{GraphFunctionPackage.Capture(source.Document,external.Id);throw new Exception("Global state copied");}
        catch(GraphDiagnosticException error) when(error.Code=="GRAPH_REFERENCE"){}
        var saved=await ProjectService.SaveSceneGraphAsync(project,sourceScene,source.Document,null);
        var target=SceneGraphDraft.Create("Destination",[]);
        target.AddFunction(g.Name,40,450,680);
        Guid result=target.AddVariable("Answer",0);
        var before=target.Document;
        Guid importedEntry=target.ImportFunctionPackage(package,40,900);
        var imported=target.Document;
        var importedF=target.LocalFunctions().Single(x=>x.EntryNodeId==importedEntry);
        var importedG=target.LocalFunctions().Single(x=>x.Name==g.Name+" (2)");
        if(target.LocalFunctions().Length!=3||importedF.Id==f.Id||importedG.Inputs[0].Id==gIn||
            target.Document.Nodes.Any(n=>package.Nodes.Any(p=>p.Id==n.Id))||
            GraphNodeNotes.Read(imported)!.Values.Single()!="Сохранить пояснение")
            throw new Exception("Independent identities/names and notes");
        target.Undo(false);if(!ReferenceEquals(target.Document,before))throw new Exception("Package undo");
        target.Undo(true);if(!ReferenceEquals(target.Document,imported))throw new Exception("Package redo");
        Guid start=target.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid message=target.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        Guid caller=target.AddNode(GraphNodeTypes.CallFunction,350,50);
        target.Connect(start,"out",caller);target.Connect(caller,"out",message);
        target.SetFunctionCall(caller,importedF.Id,new Dictionary<Guid,JsonElement>{{importedF.Inputs[0].Id,JsonSerializer.SerializeToElement(5)}},
            new Dictionary<Guid,Guid>{{importedF.Outputs[0].Id,result}});
        var execution=target.Compile().Instantiate();execution.Start();
        if(execution.ReadInt(result)!=12)throw new Exception("Imported nested function result");
        var targetSaved=await ProjectService.SaveSceneGraphAsync(project,targetScene,before,null);
        var targetSource=await ProjectService.ReadSceneGraphSourceAsync(project,targetScene);
        var dialog=new GraphEditorWindow(project,targetScene,targetSource,[sourceScene,targetScene]);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            await Task.Delay(100);
            Find<Button>(dialog,"GraphFunctionLibrary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(130);
            var library=dialog.OwnedWindows.Single(w=>w.Name=="GraphFunctionLibraryDialog"&&w.IsVisible);
            Find<ComboBox>(library,"GraphFunctionLibrarySource").SelectedIndex=2;
            Find<Button>(library,"GraphFunctionLibraryLoad").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<80&&Find<ComboBox>(library,"GraphFunctionLibraryPicker").Items.Count==0;i++)await Task.Delay(30);
            var options=Find<ComboBox>(library,"GraphFunctionLibraryPicker");
            if(options.Items.Count!=3)throw new Exception("Saved scene function catalog");
            var search=Find<TextBox>(library,"GraphFunctionLibrarySearch");
            search.Text="НЕСУЩЕСТВУЮЩАЯ ФУНКЦИЯ";
            if(options.Items.Count!=0||Find<Button>(library,"GraphFunctionLibraryImport").IsEnabled||Find<Button>(library,"GraphFunctionLibraryTest").IsEnabled)
                throw new Exception("Empty search retained selection or action");
            search.Text="УНИКАЛЬНАЯ ФОРМУЛА";
            if(options.Items.Count!=1||options.SelectedItem?.ToString()!=f.Name||!(Find<TextBlock>(library,"GraphFunctionLibraryInfo").Text??"").Contains("Уникальная формула"))
                throw new Exception("Description search or preview");
            search.Text=f.Id.ToString("D");if(options.Items.Count!=1)throw new Exception("Function UUID search");
            search.Text="";if(options.Items.Count!=3||options.SelectedItem?.ToString()!=f.Name)throw new Exception("Search clear lost selection");
            options.SelectedIndex=2;await Task.Delay(60);
            if(Find<Button>(library,"GraphFunctionLibraryImport").IsEnabled||Find<Button>(library,"GraphFunctionLibraryTest").IsEnabled)
                throw new Exception("External dependency offered for import or isolated execution");
            options.SelectedIndex=0;await Task.Delay(60);
            if(!Find<Button>(library,"GraphFunctionLibraryImport").IsEnabled)throw new Exception("Portable function not offered");
            Find<Button>(library,"GraphFunctionLibraryTest").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var tester=library.OwnedWindows.Single(w=>w.Name=="GraphFunctionTestDialog"&&w.IsVisible);
            try
            {
                var field=Find<TextBox>(tester,"GraphFunctionTestInput0");
                var report=Find<TextBlock>(tester,"GraphFunctionTestReport");
                if(field.Text!="0"||report.Text!=EditorLocalization.Get("GraphFunctionTestReady"))throw new Exception("Isolated test executed automatically");
                field.Text="2147483648";Find<Button>(tester,"GraphFunctionTestRun").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(report.Text!=EditorLocalization.Format("GraphFunctionTestInvalid",package.Root.Inputs.Single().Name))throw new Exception("Invalid Int32 accepted");
                field.Text="5";Find<Button>(tester,"GraphFunctionTestRun").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!(report.Text??"").Contains("Итог = 12"))throw new Exception("Nested function tester result");
                field.Text="2";if(report.Text!=EditorLocalization.Get("GraphFunctionTestReady"))throw new Exception("Stale test result");
                Find<Button>(tester,"GraphFunctionTestRun").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!(report.Text??"").Contains("Итог = 6"))throw new Exception("Repeated isolated function test");
            }
            finally{tester.Close();}
            Find<Button>(library,"GraphFunctionLibraryImport").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            if(library.IsVisible||Find<TextBox>(dialog,"GraphFunctionName").Text!=f.Name)throw new Exception("Library imported entry selection");
            var description=Find<TextBox>(dialog,"GraphFunctionDescription");
            if(description.Text!="Уникальная формула для проверки поиска")throw new Exception("Imported description lost");
            description.Text="Независимое описание копии";
            Find<Button>(dialog,"GraphFunctionDescriptionApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Find<TextBox>(dialog,"GraphFunctionDescription").Text!="Независимое описание копии")throw new Exception("Description editor apply");
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("SaveNow"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Library graph save");
        }
        finally
        {
            foreach(var owned in dialog.OwnedWindows.Where(w=>w.IsVisible).ToArray())owned.Close();
            if(dialog.IsVisible)dialog.Close(false);await opened;
        }
        var importedAsset=await ProjectService.LoadSceneGraphAsync(project,targetScene)??throw new Exception("Library graph load");
        var importedFunctions=new SceneGraphDraft(importedAsset.Document,[]).LocalFunctions();
        if(importedAsset.Digest==targetSaved.Digest||importedFunctions.Length!=3||
            importedFunctions.Single(x=>x.Name==f.Name).Description!="Независимое описание копии"||
            (await ProjectService.ReadSceneGraphSourceAsync(project,sourceScene))?.Digest!=saved.Digest)
            throw new Exception("Library save altered source graph or did not persist target");
    }

    /// <summary>Exercise built-in function recipes over boundary values and import a real editable starter from the library.</summary>
    private async Task VerifyGraphFunctionRecipesAsync(DirectoryInfo root)
    {
        var catalog=GraphFunctionRecipeCatalog.Create();
        var declarations=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(declarations.Length!=4||catalog.Variables.Length!=0)throw new Exception("Starter function catalog scope");
        int[] Evaluate(string key,params int[] arguments)
        {
            var definition=declarations.Single(f=>f.Name==EditorLocalization.Get(key));
            var package=GraphFunctionPackage.Capture(catalog,definition.Id);
            var draft=SceneGraphDraft.Create("Recipe test",[]);
            Guid entry=draft.ImportFunctionPackage(package,40,450);
            var function=draft.LocalFunctions().Single(f=>f.EntryNodeId==entry);
            var outputs=function.Outputs.Select((p,i)=>draft.AddVariable("Output "+i,0)).ToArray();
            Guid start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            Guid message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
            Guid call=draft.AddNode(GraphNodeTypes.CallFunction,350,50);
            draft.Connect(start,"out",call);draft.Connect(call,"out",message);
            draft.SetFunctionCall(call,function.Id,function.Inputs.Select((p,i)=>(p.Id,Value:JsonSerializer.SerializeToElement(arguments[i]))).ToDictionary(p=>p.Id,p=>p.Value),
                function.Outputs.Select((p,i)=>(p.Id,Value:outputs[i])).ToDictionary(p=>p.Id,p=>p.Value));
            var runtime=draft.Compile().Instantiate();runtime.Start();
            if(runtime.InspectVariables().Length!=outputs.Length)throw new Exception("Recipe exposed local parameter");
            return outputs.Select(runtime.ReadInt).ToArray();
        }
        if(!Evaluate("GraphRecipeMinMax",int.MaxValue,int.MinValue).SequenceEqual(new[]{int.MinValue,int.MaxValue})||
           !Evaluate("GraphRecipeMinMax",8,8).SequenceEqual(new[]{8,8})||
           Evaluate("GraphRecipeClamp",-20,100,0).Single()!=0||
           Evaluate("GraphRecipeClamp",37,100,0).Single()!=37||
           Evaluate("GraphRecipeClamp",int.MaxValue,int.MinValue,0).Single()!=0||
           Evaluate("GraphRecipeWrap",-1,4).Single()!=3||
           Evaluate("GraphRecipeWrap",int.MinValue,int.MaxValue).Single()!=int.MaxValue-1||
           Evaluate("GraphRecipeWrap",12,0).Single()!=0||
           Evaluate("GraphRecipeWrap",12,-4).Single()!=0||
           Evaluate("GraphRecipeToggle",0).Single()!=1||Evaluate("GraphRecipeToggle",int.MinValue).Single()!=0)
            throw new Exception("Built-in function boundary behaviour");
        var project=await _projectService.CreateAsync(root.FullName,"Graph starter recipes");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var dialog=new GraphEditorWindow(project,scene,null);
        var opened=dialog.ShowDialog<bool>(this);
        T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            await Task.Delay(100);
            Find<Button>(dialog,"GraphFunctionLibrary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            var library=dialog.OwnedWindows.Single(w=>w.Name=="GraphFunctionLibraryDialog"&&w.IsVisible);
            var options=Find<ComboBox>(library,"GraphFunctionLibraryPicker");
            if(Find<ComboBox>(library,"GraphFunctionLibrarySource").SelectedIndex!=1||options.Items.Count!=4)
                throw new Exception("Empty graph should open ready functions by default");
            options.SelectedIndex=2;await Task.Delay(60);
            Find<Button>(library,"GraphFunctionLibraryImport").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            if(Find<TextBox>(dialog,"GraphFunctionName").Text!=EditorLocalization.Get("GraphRecipeWrap"))
                throw new Exception("Starter imported entry");
            Find<Button>(dialog,"GraphFunctionTest").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var tester=dialog.OwnedWindows.Single(w=>w.Name=="GraphFunctionTestDialog"&&w.IsVisible);
            try
            {
                Find<TextBox>(tester,"GraphFunctionTestInput0").Text="-1";
                Find<TextBox>(tester,"GraphFunctionTestInput1").Text="4";
                Find<Button>(tester,"GraphFunctionTestRun").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!(Find<TextBlock>(tester,"GraphFunctionTestReport").Text??"").Contains(EditorLocalization.Get("GraphRecipeResult")+" = 3"))
                    throw new Exception("Built-in function entry tester");
            }
            finally{tester.Close();}
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("SaveNow"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Starter save");
        }
        finally
        {
            foreach(var owned in dialog.OwnedWindows.Where(w=>w.IsVisible).ToArray())owned.Close();
            if(dialog.IsVisible)dialog.Close(false);await opened;
        }
        var loaded=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Starter graph reload");
        var saved=new SceneGraphDraft(loaded.Document,[]);
        var f=saved.LocalFunctions().Single();
        if(f.Name!=EditorLocalization.Get("GraphRecipeWrap")||f.Inputs.Length!=2||f.Outputs.Length!=1||
           string.IsNullOrEmpty(saved.NodeNote(f.EntryNodeId)))throw new Exception("Starter source or notes lost");
    }

    /// <summary>Real F5 debugger shows copied arguments/results and keeps historical invocations immutable.</summary>
    private async Task VerifyGraphFunctionTraceAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Graph function trace");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var draft = SceneGraphDraft.Create("Function trace", []);
        Guid count = draft.AddVariable("Counter", 0);
        Guid entry = draft.AddFunction("Добавить единицу", 40, 450, 900);
        var function = draft.LocalFunctions().Single();
        Guid input = draft.AddFunctionParameter(function.Id, false, "Число", 0);
        Guid output = draft.AddFunctionParameter(function.Id, true, "Итог", 1);
        Guid exit = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.ReturnFunction).Id;
        Guid add = draft.AddNode(GraphNodeTypes.AddInt, 350, 450);
        draft.Connect(entry, "out", add); draft.Connect(add, "out", exit);
        draft.SetProperties(add, "", output, 0, operandVariable: input);
        Guid timer = draft.AddNode(GraphNodeTypes.Timer, 40, 250);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        Guid call = draft.AddNode(GraphNodeTypes.CallFunction, 350, 250);
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        draft.Connect(timer, "out", call); draft.Connect(call, "out", end);
        draft.SetFunctionCall(call, function.Id, new Dictionary<Guid, JsonElement>{{input, JsonSerializer.SerializeToElement(count)}},
            new Dictionary<Guid, Guid>{{output,count}});
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default, graph: graph.Compiled);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100); world.SetPaused(true);
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.InspectLogic()!.FunctionCalls.Length != 0 || world.LogicFunctionTraceEnabled)
                throw new Exception("Function capture enabled by default");
            preview.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() ==
                EditorLocalization.Get("GraphDebugShow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            T Find<T>(string name) where T : Control => preview.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
            var traceToggle = Find<CheckBox>("GraphFunctionTraceRecord");
            var historyToggle = Find<CheckBox>("GraphHistoryRecord");
            var report = Find<TextBlock>("GraphDebugReport");
            traceToggle.IsChecked = true;
            if (world.InspectLogic()!.FunctionCalls.Length != 0 || !world.LogicFunctionTraceEnabled)
                throw new Exception("Trace fabricated prior calls or did not opt in");
            world.Step(); preview.Render(world.CaptureSnapshot());
            var first = world.InspectLogic()!.FunctionCalls.Single();
            if (first.Inputs.Single().Value != 1 || first.Outputs.Single().Value != 2 || first.CallNodeId != call ||
                !(report.Text ?? "").Contains("Число = 1") || !(report.Text ?? "").Contains("Итог = 2"))
                throw new Exception("Live F5 call argument/result report");
            traceToggle.IsChecked = false;
            if (world.InspectLogic()!.FunctionCalls.Length != 0) throw new Exception("Trace not released when disabled");
            historyToggle.IsChecked = true;
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.InspectLogicHistory().Single().Snapshot.FunctionCalls.Single().Outputs.Single().Value != 3)
                throw new Exception("History did not capture function results");
            world.Step(); preview.Render(world.CaptureSnapshot());
            Find<ComboBox>("GraphHistoryEvent").SelectedIndex = 2;
            if (!(report.Text ?? "").Contains("Итог = 3") || first.Outputs.Single().Value != 2 ||
                world.InspectLogic()!.FunctionCalls.Single().Outputs.Single().Value != 4)
                throw new Exception("Historical function result was changed by current event");
            CaptureTestWindow(preview, "graph-function-call-trace");
            historyToggle.IsChecked = false;
            if (!world.SetLogicBreakpointEnabled(add,true)) throw new Exception("Cannot arm function body breakpoint");
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.LastLogicBreakpointHit?.Event.Snapshot.FunctionCalls.Single().Outputs.Single().Value != 5)
                throw new Exception("Breakpoint did not capture completed function call");
            world.ClearLogicBreakpoints(); world.Step();
            if (world.InspectLogic()!.FunctionCalls.Length != 0 || world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 6)
                throw new Exception("Recording affected execution or retained calls when stopped");
        }
        finally { preview.Close(); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graph.Digest)
            throw new Exception("Debugger changed graph source");
    }

    /// <summary>Exercise bounded event recording through the actual F5 controls and native fixed ticks.</summary>
    private async Task VerifyGraphEventHistoryAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Graph event history");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var draft = SceneGraphDraft.Create("History", []);
        var count = draft.AddVariable("Counter", 0);
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 250);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 320, 250);
        draft.SetProperties(add, "", count, 1);
        var store = draft.AddNode(GraphNodeTypes.StoreSessionInt, 640, 250);
        draft.SetProperties(store, "Recorded", count, 0);
        draft.Connect(timer, "out", add); draft.Connect(add, "out", store); draft.Connect(store, "out", end);
        foreach (var type in new[] { GraphNodeTypes.KeyDown, GraphNodeTypes.KeyUp })
        {
            var key = draft.AddNode(type, 0, 550);
            draft.SetProperties(key, "A", null, 0); draft.Connect(key, "out", end);
        }
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, graph: graph.Compiled))
        {
            world.SetPaused(true);
            var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
            preview.Show();
            try
            {
                await Task.Delay(100);
                world.SetPaused(true);
                if (world.LogicHistoryEnabled || world.InspectLogicHistory().Length != 0)
                    throw new Exception("History enabled by default");
                preview.Render(world.CaptureSnapshot());
                preview.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() ==
                    EditorLocalization.Get("GraphDebugShow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
                T Find<T>(string name) where T : Control => preview.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
                var check = Find<CheckBox>("GraphHistoryRecord");
                var picker = Find<ComboBox>("GraphHistoryEvent");
                var clear = Find<Button>("GraphHistoryClear");
                var report = Find<TextBlock>("GraphDebugReport");
                check.IsChecked = true;
                if (!world.LogicHistoryEnabled || world.InspectLogicHistory().Length != 0)
                    throw new Exception("History did not opt in or fabricated previous events");
                for (int tick = 1; tick <= 35; tick++) world.Step();
                preview.Render(world.CaptureSnapshot());
                var history = world.InspectLogicHistory();
                if (history.Length != 32 || history[0].Tick != 4 || history[^1].Tick != 35 ||
                    history.Select(e => e.Revision).Distinct().Count() != 32 ||
                    history.Any(e => e.Snapshot.EventType != "GraphTimer" || e.Snapshot.Error is not null ||
                        e.Snapshot.Variables.Single(v => v.Id == count).Value != e.Tick ||
                        e.Session.Single().Key != "Recorded" || e.Session.Single().Value != e.Tick ||
                        !e.Snapshot.Trace.Any(n => n.Id == store)))
                    throw new Exception("History fixed-tick/session snapshots or eviction");
                if (picker.ItemCount != 33 || picker.SelectedIndex != 0) throw new Exception("History list not populated");
                picker.SelectedIndex = 31; // tick 5 remains retained for one additional tick
                string ReadReport() => report.Text ?? "";
                if (!ReadReport().Contains("Counter = 5") || !ReadReport().Contains("Recorded = 5"))
                    throw new Exception("Historical report uses live state");
                world.Step(); preview.Render(world.CaptureSnapshot());
                if (picker.SelectedIndex != 32 || !ReadReport().Contains("Counter = 5") ||
                    world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 36)
                    throw new Exception("History selection changed live simulation or was lost");
                await Task.Delay(100);
                CaptureTestWindow(preview, "graph-event-history");
                world.Step(); preview.Render(world.CaptureSnapshot());
                if (picker.SelectedIndex != 0 || !ReadReport().Contains("Counter = 37") ||
                    history[1].Snapshot.Variables.Single(v => v.Id == count).Value != 5)
                    throw new Exception("Expired history didn't return to live or old snapshot was mutated");
                world.SetPreviewFocus(true);
                world.SetGraphKey("A", true); world.SetGraphKey("A", false); world.Step();
                var sameTick = world.InspectLogicHistory().Where(e => e.Tick == 38).ToArray();
                if (sameTick.Length != 3 || !sameTick.Select(e => e.Snapshot.EventType).SequenceEqual(
                    new[] { "GraphKeyDown", "GraphKeyUp", "GraphTimer" }) || sameTick[0].Snapshot.Key != "A")
                    throw new Exception("Same-tick dispatch ordering");
                preview.Render(world.CaptureSnapshot());
                clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!world.LogicHistoryEnabled || world.InspectLogicHistory().Length != 0 || picker.ItemCount != 1)
                    throw new Exception("Clear should preserve recording");
                world.Step(); preview.Render(world.CaptureSnapshot());
                check.IsChecked = false;
                world.Step();
                if (world.LogicHistoryEnabled || world.InspectLogicHistory().Length != 0)
                    throw new Exception("Disabled recording retained or collected events");
            }
            finally { preview.Close(); }
        }
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, graph: graph.Compiled))
        {
            world.SetPaused(true); world.SetPreviewFocus(true);
            world.SetLogicHistoryEnabled(true);
            world.Step();
            for (int i = 0; i < 65; i++) { world.SetGraphKey("A", true); world.SetGraphKey("A", false); }
            world.Step();
            var history = world.InspectLogicHistory();
            if (history.Length != 2 || history[0].Snapshot.Error is not null || history[1].Tick != 2 ||
                history[1].Snapshot.Error?.Contains("GRAPH_INPUT_OVERFLOW") != true ||
                history[1].Snapshot.Variables.Single(v => v.Id == count).Value != 1 ||
                history[1].Session.Single().Value != 1)
                throw new Exception("Fault history not isolated");
            world.Step();
            if (world.InspectLogicHistory().Length != 2) throw new Exception("Faulted graph kept dispatching");
        }
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, graph: graph.Compiled))
        {
            world.SetLogicHistoryEnabled(true);
            var update = world.Update(5.0 / 60);
            if (update.StepsExecuted != 5 || !world.InspectLogicHistory().Select(e => e.Tick)
                .SequenceEqual(new long[] { 1, 2, 3, 4, 5 }))
                throw new Exception("History catch-up collapsed dispatch ticks");
        }
        var game = RuntimePreviewWindow.OpenGame(project.ProjectFilePath, Path.Combine(root.FullName, "HistoryGameSaves"));
        try
        {
            game.Show();
            await Task.Delay(150);
            if (game.GetVisualDescendants().OfType<Control>().Any(c => c.IsEffectivelyVisible &&
                (c.Name is "GraphHistoryRecord" or "GraphFunctionTraceRecord" or "GraphHistoryEvent" or "GraphHistoryClear" or "GraphBreakpointNode" or "GraphBreakpointSearch" or "GraphBreakpointToggle" or "GraphBreakpointClear" ||
                    c is Button b && b.Content?.ToString() == EditorLocalization.Get("GraphDebugShow"))))
                throw new Exception("History tools leaked into standalone game");
        }
        finally { game.Close(); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graph.Digest)
            throw new Exception("Debug recording changed graph source");
    }

    /// <summary>A watched node pauses only after its complete fixed tick, with a retained event snapshot.</summary>
    private async Task VerifyGraphBreakpointAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Graph breakpoint");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var draft = SceneGraphDraft.Create("Breakpoint", []);
        var count = draft.AddVariable("Counter", 0);
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 250);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 320, 250);
        draft.SetProperties(add, "", count, 1);
        draft.Connect(timer, "out", add); draft.Connect(add, "out", end);
        var key = draft.AddNode(GraphNodeTypes.KeyDown, 0, 550);
        draft.SetProperties(key, "A", null, 0);
        var keyAdd = draft.AddNode(GraphNodeTypes.AddInt, 320, 550);
        draft.SetProperties(keyAdd, "", count, 100);
        draft.Connect(key, "out", keyAdd); draft.Connect(keyAdd, "out", end);
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, graph: graph.Compiled))
        {
            if (world.LogicBreakpointArmed || world.InspectLogicNodes().Length != draft.Document.Nodes.Length ||
                !world.SetLogicBreakpointEnabled(end, true) || !world.SetLogicBreakpointEnabled(timer, true) ||
                !world.SetLogicBreakpointEnabled(keyAdd, true) || world.SetLogicBreakpointEnabled(Guid.NewGuid(), true) ||
                !world.InspectLogicBreakpoints().SequenceEqual(new[] { end, timer, keyAdd }.Order()))
                throw new Exception("Breakpoint catalog, default or validation");
            long configuration = world.LogicBreakpointRevision;
            if (!world.SetLogicBreakpointEnabled(end, true) || world.LogicBreakpointRevision != configuration)
                throw new Exception("Arming an existing breakpoint was not idempotent");
            world.SetPreviewFocus(true);
            world.SetGraphKey("A", true);
            var update = world.Update(5.0 / 60);
            var hit = world.LastLogicBreakpointHit ?? throw new Exception("Breakpoint was not hit");
            if (update.StepsExecuted != 1 || !world.LogicBreakpointHitThisAdvance || hit.Node != keyAdd || hit.Event.Tick != 1 ||
                hit.Event.Snapshot.EventType != "GraphKeyDown" || !hit.Event.Snapshot.Trace.Any(n => n.Id == end) ||
                hit.Event.Snapshot.Variables.Single(v => v.Id == count).Value != 100 ||
                world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 101 ||
                world.InspectLogicHistory().Length != 0)
                throw new Exception("Breakpoint interrupted atomic event/tick, overran catch-up or lost first-hit snapshot");
            // The first hit follows execution order, not the order of arming or UUID order.
            world.SetLogicBreakpointEnabled(end, false);
            world.SetLogicBreakpointEnabled(timer, false);
            if (!ReferenceEquals(world.LastLogicBreakpointHit, hit) || world.LogicBreakpointCount != 1)
                throw new Exception("Removing unrelated breakpoints discarded the retained hit");
            update = world.Update(5.0 / 60);
            if (update.StepsExecuted != 5 || world.LogicBreakpointHitThisAdvance ||
                !ReferenceEquals(world.LastLogicBreakpointHit, hit))
                throw new Exception("Previous breakpoint prevented resuming");
            world.SetLogicBreakpointEnabled(keyAdd, false);
            if (world.LastLogicBreakpointHit is not null || !world.SetLogicBreakpointEnabled(timer, true))
                throw new Exception("Timer breakpoint or removed hit");
            update = world.Update(5.0 / 60);
            if (update.StepsExecuted != 1 || world.LastLogicBreakpointHit?.Event.Tick != 7)
                throw new Exception("Timer breakpoint missed");
            world.SetPaused(true); world.Step();
            if (world.LastLogicBreakpointHit?.Event.Tick != 8 || !world.LogicBreakpointHitThisAdvance)
                throw new Exception("Breakpoint interfered with F6");
            world.ClearLogicBreakpoints();
            world.SetPaused(false);
            if (world.Update(5.0 / 60).StepsExecuted != 5 || world.LastLogicBreakpointHit is not null)
                throw new Exception("Disarming breakpoint did not restore normal catch-up");
        }

        // Bound the watches in a separate real graph; invalid additions must leave its exact set unchanged.
        var limitDraft = SceneGraphDraft.Create("Breakpoint limit", []);
        var limitCounter = limitDraft.AddVariable("Counter", 0);
        Guid previous = limitDraft.AddNode(GraphNodeTypes.Timer, 0, 200);
        limitDraft.SetProperties(previous, "", null, 1, repeat: true);
        var candidates = new List<Guid> { previous };
        for (int i = 0; i < EngineRuntimeService.MaxLogicBreakpoints; i++)
        {
            Guid next = limitDraft.AddNode(GraphNodeTypes.AddInt, 320 + i * 320, 200);
            limitDraft.SetProperties(next, "", limitCounter, 1);
            limitDraft.Connect(previous, "out", next);
            previous = next; candidates.Add(next);
        }
        limitDraft.Connect(previous, "out", limitDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id);
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, graph: limitDraft.Compile()))
        {
            foreach (Guid node in candidates.Take(EngineRuntimeService.MaxLogicBreakpoints))
                if (!world.SetLogicBreakpointEnabled(node, true)) throw new Exception("Valid watch rejected before limit");
            Guid[] before = world.InspectLogicBreakpoints();
            long configuration = world.LogicBreakpointRevision;
            if (world.SetLogicBreakpointEnabled(candidates[^1], true) ||
                world.LogicBreakpointRevision != configuration ||
                !before.SequenceEqual(world.InspectLogicBreakpoints()))
                throw new Exception("Breakpoint limit modified previous configuration");
            world.SetLogicBreakpointEnabled(candidates[0], false);
            if (!world.SetLogicBreakpointEnabled(candidates[^1], true) ||
                world.LogicBreakpointCount != EngineRuntimeService.MaxLogicBreakpoints)
                throw new Exception("Removing a watch did not release its slot");
            world.ClearLogicBreakpoints();
            if (world.LogicBreakpointArmed || world.InspectLogicBreakpoints().Length != 0)
                throw new Exception("Clearing all watches did not release configuration");
        }

        // Real F5 host timer, pause toolbar and F6/F7 event handlers.
        if (_runtimeService is not null) throw new Exception("Existing smoke runtime");
        _runtimeGraphs = new() { [scene.SceneId] = graph };
        StartPreview(directory, scene.Entities, false, runtimeScene: scene);
        try
        {
            var preview = _runtimePreview ?? throw new Exception("Breakpoint preview absent");
            var world = _runtimeService ?? throw new Exception("Breakpoint runtime absent");
            await Task.Delay(100);
            preview.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() ==
                EditorLocalization.Get("GraphDebugShow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var watch = preview.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "GraphBreakpointNode");
            var filter = preview.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "GraphBreakpointSearch");
            var toggle = preview.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "GraphBreakpointToggle");
            var clearWatches = preview.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "GraphBreakpointClear");
            filter.Focus();
            filter.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.A, PhysicalKey = PhysicalKey.A });
            filter.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = Key.A, PhysicalKey = PhysicalKey.A });
            filter.Text = add.ToString("D")[..12];
            await Task.Delay(50);
            if (watch.ItemCount != 2) throw new Exception("Breakpoint UUID search did not narrow the catalog");
            watch.SelectedItem = watch.ItemsSource!.Cast<object>().Single(c => c.ToString()!.Contains(add.ToString("D")));
            if (world.LogicBreakpointArmed || !toggle.IsEnabled) throw new Exception("Choosing a node armed it without clicking");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            filter.Text = "not-a-graph-node";
            await Task.Delay(50);
            if (watch.ItemCount != 2 || !world.IsLogicBreakpointEnabled(add) ||
                watch.SelectedItem?.ToString()?.Contains(add.ToString("D")) != true)
                throw new Exception("Breakpoint filter hid or disarmed the watched node");
            filter.Text = GraphNodeTypes.Timer;
            await Task.Delay(50);
            if (watch.ItemCount != 3 || !world.IsLogicBreakpointEnabled(add))
                throw new Exception("Breakpoint type search failed or changed watch");
            for (int i = 0; i < 30 && !_runtimePaused; i++) await Task.Delay(50);
            if (!_runtimePaused || !StepRuntimeButton.IsEnabled || world.LastLogicBreakpointHit?.Node != add)
                throw new Exception("F5 host did not pause after committed breakpoint");
            if (world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != world.LastLogicBreakpointHit.Event.Tick)
                throw new Exception("Typing breakpoint filter fired gameplay binding");
            long tick = world.LastLogicBreakpointHit.Event.Tick;
            var report = preview.GetVisualDescendants().OfType<TextBlock>().Single(c => c.Name == "GraphDebugReport");
            if (report.Text?.Contains(add.ToString("D")) != true ||
                report.Text?.Contains(EditorLocalization.Format("GraphBreakpointHit", tick, world.LastLogicBreakpointHit.Event.Revision)) != true)
                throw new Exception("Breakpoint snapshot not selected after pause");
            await Task.Delay(100);
            CaptureTestWindow(preview, "graph-breakpoint");
            if (world.LastLogicBreakpointHit.Event.Tick != tick) throw new Exception("Paused breakpoint continued ticking");
            watch.SelectedItem = watch.ItemsSource!.Cast<object>().Single(c => c.ToString()!.Contains(timer.ToString("D")));
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (world.LogicBreakpointCount != 2 || !world.IsLogicBreakpointEnabled(timer) ||
                world.LastLogicBreakpointHit?.Node != add || !watch.SelectedItem!.ToString()!.StartsWith("✓ "))
                throw new Exception("Adding a second point changed the previous watch or its snapshot");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F6 });
            if (!_runtimePaused || world.LastLogicBreakpointHit?.Event.Tick != tick + 1 ||
                world.LastLogicBreakpointHit.Node != timer)
                throw new Exception("Breakpoint F6 did not hit first watched node in route order");
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (world.LogicBreakpointCount != 1 || world.IsLogicBreakpointEnabled(timer) || world.LastLogicBreakpointHit is not null)
                throw new Exception("Removing one point cleared other watches or retained removed hit");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F7 });
            for (int i = 0; i < 30 && !_runtimePaused; i++) await Task.Delay(50);
            if (!_runtimePaused || world.LastLogicBreakpointHit?.Event.Tick != tick + 2)
                throw new Exception("F7 did not resume and hit the next fixed tick");
            if (world.LastLogicBreakpointHit?.Node != add) throw new Exception("F7 did not hit remaining breakpoint");
            clearWatches.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (world.LogicBreakpointArmed || world.LastLogicBreakpointHit is not null ||
                world.InspectLogicBreakpoints().Length != 0 || clearWatches.IsEnabled)
                throw new Exception("Clear all not applied through F5 controls");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F7 });
            await Task.Delay(100);
            if (_runtimePaused || world.InspectLogic()!.Variables.Single(v => v.Id == count).Value <= tick + 1)
                throw new Exception("F7 did not resume after disarming");
        }
        finally { StopRuntime(); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graph.Digest)
            throw new Exception("Breakpoint modified authored graph");
    }

    private async Task VerifyGraphEditorAsync(DirectoryInfo root)
    {
        var sceneProject = await _projectService.CreateAsync(root.FullName, "Graph editor smoke");
        var scene = await _projectService.LoadMainSceneAsync(sceneProject);
        var trigger = Guid.NewGuid();
        // Recipes must compile and undo as a single operation without changing the source graph.
        for (int recipe = 0; recipe < 3; recipe++)
        {
            var recipeDraft = SceneGraphDraft.Create("Шаблоны", []);
            var original = recipeDraft.Document;
            recipeDraft.InsertRecipe(recipe, "Готово", "Попытки", 3);
            var inserted = recipeDraft.Document;
            recipeDraft.Compile();
            recipeDraft.Undo(false);
            if (!ReferenceEquals(recipeDraft.Document, original)) throw new Exception("Recipe undo is not atomic");
            recipeDraft.Undo(true);
            if (!ReferenceEquals(recipeDraft.Document, inserted)) throw new Exception("Recipe redo failed");
            try { recipeDraft.InsertRecipe(2, "Готово", "", 0); throw new Exception("Invalid recipe accepted"); }
            catch (InvalidOperationException) { }
            if (!ReferenceEquals(recipeDraft.Document, inserted)) throw new Exception("Invalid recipe changed graph");
        }
        var appearance = new GraphWorkspacePreferences
        {
            NodeStyles = new() { [GraphNodeTypes.BranchIntGe] = new(420, 260, "rectangle") }
        };
        if (appearance.Style(GraphNodeTypes.BranchIntGe).Width != 420 ||
            new GraphWorkspacePreferences.NodeAppearance(1, double.NaN, "unknown").Valid)
            throw new Exception("Graph node appearance validation");
        var nodeId = Guid.NewGuid();
        var individual = new GraphWorkspacePreferences
        {
            NodeStyles = new() { [GraphNodeTypes.BranchIntGe] = new(420, 260, "rectangle") },
            NodeOverrides = new() { [nodeId] = new(320, 220) }
        };
        if (individual.Style(GraphNodeTypes.BranchIntGe, nodeId).Width != 320 ||
            individual.Style(GraphNodeTypes.BranchIntGe, Guid.NewGuid()).Width != 420)
            throw new Exception("Individual graph node size");
        var branchLayout = new GraphWorkspacePreferences
        {
            PortLayouts = new() { [GraphNodeTypes.BranchIntGe] = ["in:top", "false:bottom", "true:bottom"] }
        };
        var top = branchLayout.Anchor(GraphNodeTypes.BranchIntGe, "in", 210, 142);
        var bottom = branchLayout.Anchor(GraphNodeTypes.BranchIntGe, "false", 210, 142);
        var other = branchLayout.Anchor(GraphNodeTypes.BranchIntGe, "true", 210, 142);
        if (top.Y != 0 || bottom.Y != 142 || bottom.X >= other.X ||
            GraphWorkspacePreferences.ValidLayout(GraphNodeTypes.BranchIntGe, ["in:top", "in:left", "true:right"]))
            throw new Exception("Graph port presentation layout");
        foreach (int recipe in new[] { 0, 1, 2 })
        {
            var script = SceneGraphDraft.Create("Скрипт", [trigger]);
            var originalScript = script.Document;
            var entry = script.AttachTriggerScript(trigger, recipe);
            script.Compile();
            if (script.AttachTriggerScript(trigger, recipe) != entry) throw new Exception("Duplicate script entry");
            script.Undo(false);
            if (!ReferenceEquals(script.Document, originalScript)) throw new Exception("Script attachment undo");
        }
        foreach (var behaviour in new[] { new SceneDecorBehaviour("patrol", 70, 120), new SceneDecorBehaviour("chase", 90, 180) })
        {
            var npc = behaviour.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "NPC" });
            if (SceneDecorBehaviour.Read(npc) != behaviour || behaviour.Create(Guid.NewGuid()) is null)
                throw new Exception("NPC behaviour round trip");
        }
        var draft = SceneGraphDraft.Create("Граф", [trigger]);
        draft.Compile();
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var variable = draft.AddVariable("Очки", 2);
        var branch = draft.AddNode(GraphNodeTypes.BranchIntGe, 300, 240);
        draft.SetProperties(branch, "", variable, 2);
        draft.Connect(start, "out", branch);
        draft.Connect(branch, "true", message);
        draft.Connect(branch, "false", end);
        draft.SetProperties(message, "Привет из графа", null, 0);
        draft.Compile();
        draft.UpdateVariable(variable, "Баллы", 3);
        if (draft.Document.Variables.Single().Name != "Баллы") throw new Exception("Variable rename");
        draft.Compile();
        try { draft.RemoveVariable(variable); throw new Exception("Referenced variable removed"); }
        catch (InvalidOperationException) { }
        var spare = draft.AddVariable("Запас", 0);
        draft.RemoveVariable(spare);
        draft.Compile();
        var before = GraphJson.Serialize(draft.Document);
        try { draft.Connect(message, "out", branch); throw new Exception("Cycle accepted"); }
        catch (InvalidOperationException) { }
        if (!before.SequenceEqual(GraphJson.Serialize(draft.Document))) throw new Exception("Cycle changed draft");
        draft.Move(message, -50, 20);
        if (draft.Find(message)!.Position.X != -50) throw new Exception("Graph node move");
        draft.Undo(false);
        if (!before.SequenceEqual(GraphJson.Serialize(draft.Document))) throw new Exception("Graph move undo");
        draft.Undo(true);
        if (draft.Find(message)!.Position.X != -50) throw new Exception("Graph move redo");
        var beforeDuplicate = draft.Document;
        Guid duplicate = draft.Duplicate(message, 600, 100);
        if (draft.Find(duplicate) is not { } clonedNode || duplicate == message ||
            clonedNode.NodeTypeId != draft.Find(message)!.NodeTypeId ||
            !clonedNode.Properties.SequenceEqual(draft.Find(message)!.Properties) ||
            draft.Document.Connections.Any(edge => edge.FromNodeId == duplicate || edge.ToNodeId == duplicate) ||
            draft.CanDuplicate(start))
            throw new Exception("Graph duplicate identity, data or edges");
        draft.Undo(false);
        if (draft.Document != beforeDuplicate) throw new Exception("Graph duplicate not atomic");
        draft.Undo(true);
        if (draft.Find(duplicate) is null) throw new Exception("Graph duplicate redo");
        draft.Undo(false);
        var beforeZone = draft.Document;
        var zoomId = draft.AddCameraZone(trigger);
        if (draft.CanAddCameraZone(trigger)) throw new Exception("Duplicate camera zone offered");
        var zoneProgram = draft.Compile().Instantiate();
        zoneProgram.Start();
        if (zoneProgram.Enter(trigger).Commands.Single() is not { Kind: GraphGameCommandKind.ZoomCamera, Value: 150 } ||
            zoneProgram.Exit(trigger).Commands.Single().Kind != GraphGameCommandKind.ResetCamera)
            throw new Exception("Camera zone event wiring");
        draft.Undo(false);
        if (draft.Document != beforeZone || !draft.CanAddCameraZone(trigger)) throw new Exception("Partial camera zone undo");
        draft.Undo(true);
        if (draft.Find(zoomId) is null) throw new Exception("Camera zone redo");
        draft.Undo(false);
        var eventNode = draft.AddNode(GraphNodeTypes.TriggerEnter, 20, 400);
        if (draft.CanAddCameraZone(trigger)) throw new Exception("Template would overwrite an existing event");
        draft.Connect(eventNode, "out", end);
        draft.Compile();
        draft.Remove(eventNode);
        if (draft.Document.Events.Any(e => e.EntryNodeId == eventNode) ||
            draft.Document.Connections.Any(e => e.FromNodeId == eventNode)) throw new Exception("Graph event deletion");
        draft.Compile();
        // New arithmetic and comparison types are editable with the same draft contract.
        var mathDraft = SceneGraphDraft.Create("Math test", []);
        var mathStart = mathDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var mathMessage = mathDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var mathEnd = mathDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var amount = mathDraft.AddVariable("Amount", 12);
        var divide = mathDraft.AddNode(GraphNodeTypes.DivideInt, 0, 100);
        var equal = mathDraft.AddNode(GraphNodeTypes.BranchIntEq, 100, 100);
        mathDraft.SetProperties(divide, "", amount, 3);
        mathDraft.SetProperties(equal, "", amount, 4);
        mathDraft.Connect(mathStart, "out", divide);
        mathDraft.Connect(divide, "out", equal);
        mathDraft.Connect(equal, "true", mathMessage);
        mathDraft.Connect(equal, "false", mathEnd);
        var math = mathDraft.Compile().Instantiate();
        math.Start();
        if (math.ReadInt(amount) != 4) throw new Exception("Graph draft arithmetic");
        var mathBefore = GraphJson.Serialize(mathDraft.Document);
        try { mathDraft.SetProperties(divide, "", amount, 0); throw new Exception("Zero divisor accepted"); }
        catch (InvalidOperationException) { }
        if (!mathBefore.SequenceEqual(GraphJson.Serialize(mathDraft.Document))) throw new Exception("Zero divisor changed draft");
        var divisor = mathDraft.AddVariable("Divisor", 6);
        mathDraft.SetProperties(divide, "", amount, 0, operandVariable: divisor);
        var variableMath = mathDraft.Compile().Instantiate();
        variableMath.Start();
        if (variableMath.ReadInt(amount) != 2) throw new Exception("Graph draft variable operand");
        try { mathDraft.RemoveVariable(divisor); throw new Exception("Operand variable removed"); }
        catch (InvalidOperationException) { }
        mathDraft.Compile();
        // F6 advances timer state by exactly one fixed tick. Running updates count actual native steps.
        var timeDraft = SceneGraphDraft.Create("Timer test", []);
        var count = timeDraft.AddVariable("TimerTicks", 0);
        var once = timeDraft.AddNode(GraphNodeTypes.Timer, 0, 200);
        timeDraft.SetProperties(once, "", null, 2, repeat: false);
        var repeating = timeDraft.AddNode(GraphNodeTypes.Timer, 0, 400);
        timeDraft.SetProperties(repeating, "", null, 3, repeat: true);
        var onceAdd = timeDraft.AddNode(GraphNodeTypes.AddInt, 200, 200);
        timeDraft.SetProperties(onceAdd, "", count, 10);
        var repeatAdd = timeDraft.AddNode(GraphNodeTypes.AddInt, 200, 400);
        timeDraft.SetProperties(repeatAdd, "", count, 1);
        var timeEnd = timeDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        timeDraft.Connect(once, "out", onceAdd); timeDraft.Connect(onceAdd, "out", timeEnd);
        timeDraft.Connect(repeating, "out", repeatAdd); timeDraft.Connect(repeatAdd, "out", timeEnd);
        var compiledClock = timeDraft.Compile();
        using (var timeWorld = EngineRuntimeService.StartScene(Path.GetDirectoryName(sceneProject.ProjectFilePath)!,
            scene.Entities, null, 1, SceneMovementKeys.Default, graph: compiledClock))
        {
            int Count() => timeWorld.InspectLogic()!.Variables.Single(v => v.Id == count).Value;
            timeWorld.SetPaused(true);
            if (Count() != 0) throw new Exception("Timer graph started prematurely");
            timeWorld.Step();
            if (Count() != 0) throw new Exception("Timer first tick");
            timeWorld.Step();
            if (Count() != 10) throw new Exception("One-shot timer");
            timeWorld.Step();
            if (Count() != 11) throw new Exception("Repeating timer");
            for (int tick = 0; tick < 3; tick++) timeWorld.Step();
            if (Count() != 12 || timeWorld.InspectLogic()?.EventType != "GraphTimer") throw new Exception("F6 timer state");
            timeWorld.SetPaused(false);
            var result = timeWorld.Update(0.1);
            if (result.StepsExecuted == 0 || Count() != 12 + (int)(result.StepsExecuted / 3))
                throw new Exception("Running timer fixed ticks");
        }
        using (var resetClock = EngineRuntimeService.StartScene(Path.GetDirectoryName(sceneProject.ProjectFilePath)!,
            scene.Entities, null, 1, SceneMovementKeys.Default, graph: compiledClock))
            if (resetClock.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 0)
                throw new Exception("Timer world reset");

        var keyDraft = SceneGraphDraft.Create("Keyboard test", []);
        var keyCount = keyDraft.AddVariable("KeyCount", 0);
        var pressNode = keyDraft.AddNode(GraphNodeTypes.KeyDown, 0, 200);
        keyDraft.SetProperties(pressNode, "A", null, 0);
        var releaseNode = keyDraft.AddNode(GraphNodeTypes.KeyUp, 0, 400);
        keyDraft.SetProperties(releaseNode, "A", null, 0);
        var pressAdd = keyDraft.AddNode(GraphNodeTypes.AddInt, 200, 200);
        keyDraft.SetProperties(pressAdd, "", keyCount, 1);
        var releaseAdd = keyDraft.AddNode(GraphNodeTypes.AddInt, 200, 400);
        keyDraft.SetProperties(releaseAdd, "", keyCount, 10);
        var keyEnd = keyDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        keyDraft.Connect(pressNode, "out", pressAdd); keyDraft.Connect(pressAdd, "out", keyEnd);
        keyDraft.Connect(releaseNode, "out", releaseAdd); keyDraft.Connect(releaseAdd, "out", keyEnd);
        var keyProgram = keyDraft.Compile();
        using (var keyWorld = EngineRuntimeService.StartScene(Path.GetDirectoryName(sceneProject.ProjectFilePath)!,
            scene.Entities, null, 1, SceneMovementKeys.Default, graph: keyProgram))
        {
            int CountKeys() => keyWorld.InspectLogic()!.Variables.Single(v => v.Id == keyCount).Value;
            keyWorld.SetPaused(true); keyWorld.SetPreviewFocus(true);
            if (!keyWorld.SetGraphKey("A", true) || !keyWorld.SetGraphKey("A", true) || keyWorld.SetGraphKey("B", true) ||
                CountKeys() != 0) throw new Exception("Queued graph keyboard event");
            keyWorld.Step();
            if (CountKeys() != 1) throw new Exception("Graph key repeat was not coalesced");
            keyWorld.SetGraphKey("A", true); keyWorld.Step();
            if (CountKeys() != 1) throw new Exception("Held key generated duplicate graph events");
            keyWorld.SetGraphKey("A", false); keyWorld.Step();
            if (CountKeys() != 11 || keyWorld.InspectLogic()?.Key != "A") throw new Exception("Graph key release");
            keyWorld.SetGraphKey("A", true); keyWorld.SetPreviewFocus(false); keyWorld.Step();
            if (CountKeys() != 11) throw new Exception("Focus loss did not discard graph key events");
            var keyPreview = new RuntimePreviewWindow(Path.GetDirectoryName(sceneProject.ProjectFilePath)!, keyWorld, SceneCamera.Read(scene));
            keyPreview.Show();
            try
            {
                await Task.Delay(100);
                keyWorld.SetPreviewFocus(true);
                keyPreview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.A });
                keyWorld.Step();
                if (CountKeys() != 12) throw new Exception("Preview physical-key graph event without player");
                keyPreview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, PhysicalKey = PhysicalKey.A });
                keyWorld.Step();
                if (CountKeys() != 22) throw new Exception("Preview physical-key release");
            }
            finally { keyPreview.Close(); }
        }
        using (var overflowWorld = EngineRuntimeService.StartScene(Path.GetDirectoryName(sceneProject.ProjectFilePath)!,
            scene.Entities, null, 1, SceneMovementKeys.Default, graph: keyProgram))
        {
            overflowWorld.SetPaused(true); overflowWorld.SetPreviewFocus(true);
            for (int i = 0; i < 65; i++) { overflowWorld.SetGraphKey("A", true); overflowWorld.SetGraphKey("A", false); }
            overflowWorld.Step();
            if (overflowWorld.InspectLogic()?.Error?.Contains("GRAPH_INPUT_OVERFLOW") != true ||
                overflowWorld.InspectLogic()!.Variables.Single(v => v.Id == keyCount).Value != 0)
                throw new Exception("Graph input overflow not isolated");
        }

        // Visibility graph commands change the actual view, not collider geometry or native identity.
        var visualScene = await _projectService.CreateSceneAsync(sceneProject, "Visibility");
        var visual = SceneBox2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Visible box" }, new SceneBox2D(32, 32));
        visualScene = visualScene with { Entities = [visual] };
        await _projectService.SaveSceneAsync(sceneProject, visualScene);
        var visualDraft = SceneGraphDraft.Create("Visibility", [], sceneEntities: ProjectService.GraphEntities(visualScene));
        var visualStart = visualDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var visualMessage = visualDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var visualEnd = visualDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var hide = visualDraft.AddNode(GraphNodeTypes.SetVisible, 150, 100);
        visualDraft.SetProperties(hide, "", visual.Id, 0, visible: false);
        var show = visualDraft.AddNode(GraphNodeTypes.SetVisible, 150, 200);
        visualDraft.SetProperties(show, "", visual.Id, 0, visible: true);
        var showKey = visualDraft.AddNode(GraphNodeTypes.KeyDown, 0, 200);
        visualDraft.SetProperties(showKey, "V", null, 0);
        visualDraft.Connect(visualStart, "out", hide);
        visualDraft.Connect(hide, "out", visualMessage);
        // A held key temporarily focuses the camera. Release returns to the authored free view.
        var followVisual = visualDraft.AddNode(GraphNodeTypes.FollowCamera, 180, 260);
        visualDraft.SetProperties(followVisual, "", visual.Id, 0);
        var zoomVisual = visualDraft.AddNode(GraphNodeTypes.ZoomCamera, 360, 260);
        visualDraft.SetProperties(zoomVisual, "", null, 175);
        visualDraft.Connect(showKey, "out", followVisual);
        visualDraft.Connect(followVisual, "out", zoomVisual);
        visualDraft.Connect(zoomVisual, "out", show);
        var displayValue = visualDraft.AddVariable("Score", 42);
        var displayNode = visualDraft.AddNode(GraphNodeTypes.MessageInt, 400, 200);
        visualDraft.SetProperties(displayNode, "Счёт: ", displayValue, 0);
        visualDraft.Connect(show, "out", displayNode);
        visualDraft.Connect(displayNode, "out", visualEnd);
        var releaseVisual = visualDraft.AddNode(GraphNodeTypes.KeyUp, 0, 400);
        visualDraft.SetProperties(releaseVisual, "V", null, 0);
        var clearVisual = visualDraft.AddNode(GraphNodeTypes.ClearMessage, 150, 400);
        visualDraft.Connect(releaseVisual, "out", clearVisual);
        var restoreView = visualDraft.AddNode(GraphNodeTypes.ResetCamera, 360, 400);
        visualDraft.Connect(clearVisual, "out", restoreView);
        visualDraft.Connect(restoreView, "out", visualEnd);
        VerifyGraphCameraValidation(visualDraft, zoomVisual, followVisual);
        var visualAsset = await ProjectService.SaveSceneGraphAsync(sceneProject, visualScene, visualDraft.Document, null);
        var visualPath = Path.GetDirectoryName(sceneProject.ProjectFilePath)!;
        using (var visualWorld = EngineRuntimeService.StartScene(visualPath, visualScene.Entities,
            null, 1, SceneMovementKeys.Default, graph: visualAsset.Compiled))
        {
            visualWorld.SetPaused(true);
            var hidden = visualWorld.CaptureSnapshot().Single();
            if (hidden.Id != visual.Id || hidden.Visible || visualWorld.PreviewGeometry(hidden) is not { })
                throw new Exception("Visibility must preserve entity and collider");
            var visualPreview = new RuntimePreviewWindow(visualPath, visualWorld, SceneCamera.Default);
            visualPreview.Show();
            try
            {
                await Task.Delay(150);
                visualPreview.Render(visualWorld.CaptureSnapshot());
                if (visualPreview.GetVisualDescendants().OfType<Border>().Any(b => b.Tag is Guid tag && tag == visual.Id))
                    throw new Exception("Hidden object drawn");
                visualWorld.SetPreviewFocus(true);
                visualWorld.SetGraphKey("V", true);
                visualWorld.Step();
                var visible = visualWorld.CaptureSnapshot().Single();
                visualPreview.Render(visualWorld.CaptureSnapshot());
                await Task.Delay(100);
                if (!visible.Visible || visible.Id != hidden.Id || visualWorld.PreviewGeometry(visible) is not { } ||
                    !visualPreview.GetVisualDescendants().OfType<Border>().Any(b => b.Tag is Guid tag && tag == visual.Id))
                    throw new Exception("Visible object or collider incorrect");
                if (!visualPreview.FollowingCamera || visualPreview.CameraZoom != 1.75)
                    throw new Exception("Graph did not focus and zoom the preview");
                visualPreview.ToggleFollowCamera();
                visualPreview.Render(visualWorld.CaptureSnapshot());
                if (visualPreview.FollowingCamera) throw new Exception("Repaint replayed the camera command");
                visualPreview.ToggleFollowCamera();
                if (visualWorld.LogicStatus != "Счёт: 42" ||
                    !visualPreview.GetVisualDescendants().OfType<TextBlock>().Any(label => label.IsVisible && label.Text == "Счёт: 42"))
                    throw new Exception("Graph variable HUD not rendered");
                visualWorld.SetGraphKey("V", false);
                visualWorld.Step();
                visualPreview.Render(visualWorld.CaptureSnapshot());
                await Task.Delay(100);
                if (visualPreview.FollowingCamera || visualPreview.CameraZoom != 1 || visualPreview.CameraCenter != default(Point))
                    throw new Exception("Reset did not restore the authored free camera");
                if (visualWorld.LogicStatus != "" ||
                    visualPreview.GetVisualDescendants().OfType<TextBlock>().Any(label => label.IsVisible && label.Text == "Счёт: 42"))
                    throw new Exception("Graph clear message");
            }
            finally { visualPreview.Close(); }
        }
        var copyScene = await _projectService.DuplicateSceneAsync(sceneProject, Path.GetFileName(visualScene.SceneFilePath), "Visibility copy");
        var copyAsset = await ProjectService.LoadSceneGraphAsync(sceneProject, copyScene);
        if (copyAsset is null || copyScene.Entities.Single().Id == visual.Id ||
            copyAsset.Document.Nodes.Where(n => n.NodeTypeId is GraphNodeTypes.SetVisible or GraphNodeTypes.FollowCamera)
                .Any(n => n.Properties["entity_id"].GetGuid() != copyScene.Entities.Single().Id))
            throw new Exception("Visibility copy target remap");
        try
        {
            _ = await ProjectService.LoadSceneGraphAsync(sceneProject, visualScene with
            { Entities = [visual with { Enabled = false }] });
            throw new Exception("Disabled visibility target accepted");
        }
        catch (GraphDiagnosticException err) when (err.Code == "GRAPH_REFERENCE") { }

        var zoneEntity = SceneBox2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Вход в зал" },
            new SceneBox2D(128, 128, IsTrigger: true));
        var zoneScene = scene with { Entities = [.. scene.Entities, zoneEntity] };
        var dialog = new GraphEditorWindow(sceneProject, zoneScene, null);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            Button FindButton(string key) => dialog.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            FindButton("GraphInsertCameraZone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(120);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Text == EditorLocalization.Get("GraphCameraZoom") && label.Bounds.Width > 0) ||
                FindButton("GraphInsertCameraZone").IsEnabled)
                throw new Exception("Camera zone template not visible or trigger not reserved");
            CaptureTestWindow(dialog, "camera-zone");
            var findNode = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            findNode.Text = EditorLocalization.Get("GraphCameraZoom");
            await Task.Delay(60);
            FindButton("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!FindButton("GraphDuplicateNode").IsEnabled) throw new Exception("Graph search did not focus the command");
            FindButton("GraphDuplicateNode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            if (dialog.GetVisualDescendants().OfType<TextBlock>().Count(text => text.Text == EditorLocalization.Get("GraphCameraZoom")) < 2)
                throw new Exception("Graph command copy not visible");
            FindButton("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            findNode.Text = "";
            FindButton("GraphHome").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            FindButton("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            FindButton("GraphAddNode").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            FindButton("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            FindButton("GraphCheck").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // Undo rebuilt the node cards. Wait for the next layout before inspecting or recording them.
            await Task.Delay(100);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Text == EditorLocalization.Get("GraphStart") && label.Bounds.Width > 0 &&
                label.TranslatePoint(default, dialog) is { } location && location.Y > 0 && location.Y < dialog.Bounds.Height))
                throw new Exception("Graph start card missing after undo");
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == EditorLocalization.Get("GraphValid")))
                throw new Exception("Graph UI validation");
            CaptureTestWindow(dialog, "visual-logic");
            FindButton("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (await Task.WhenAny(opened, Task.Delay(5000)) != opened || !await opened)
                throw new Exception("Graph UI did not save");
            var asset = await ProjectService.LoadSceneGraphAsync(sceneProject, scene);
            if (asset is null || asset.Document.Nodes.Length != 3 || asset.Document.Connections.Length != 2)
                throw new Exception("Graph UI save round trip");
            using (var graphWorld = EngineRuntimeService.StartScene(Path.GetDirectoryName(sceneProject.ProjectFilePath)!,
                scene.Entities, null, 1, SceneMovementKeys.Default, graph: asset.Compiled))
            {
                var preview = new RuntimePreviewWindow(Path.GetDirectoryName(sceneProject.ProjectFilePath)!, graphWorld, SceneCamera.Read(scene));
                preview.Show();
                try
                {
                    await Task.Delay(100);
                    preview.Render(graphWorld.CaptureSnapshot());
                    var debug = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get("GraphDebugShow"));
                    debug.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    // ScrollViewer materializes its newly visible content during the next layout pass.
                    await Task.Delay(150);
                    if (debug.Content?.ToString() != EditorLocalization.Get("GraphDebugHide") ||
                        !preview.GetVisualDescendants().OfType<TextBlock>().Any(label => label.IsVisible && label.Text?.Contains(EditorLocalization.Get("GraphDebugTrace")) == true))
                        throw new Exception("Graph debugger UI: " + debug.Content);
                }
                finally { preview.Close(); }
            }
            var reopen = new GraphEditorWindow(sceneProject, scene, await ProjectService.ReadSceneGraphSourceAsync(sceneProject, scene));
            var cancelled = reopen.ShowDialog<bool>(this);
            await Task.Delay(50);
            reopen.Close(false);
            if (await cancelled || !(await ProjectService.ReadSceneGraphSourceAsync(sceneProject, scene))!.Bytes.SequenceEqual(asset.Bytes))
                throw new Exception("Graph cancel changed source");
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
    }

    /// <summary>Real HUD authoring and raster checks preserve asymmetric corners, reject incompatible source replacements and share F5 rendering.</summary>
    private async Task VerifyHudNineSliceAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"HUD nine slice");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/frame-9.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites"));
        var colors=new SkiaSharp.SKColor[]{SkiaSharp.SKColors.Red,SkiaSharp.SKColors.Green,SkiaSharp.SKColors.Blue,
            SkiaSharp.SKColors.Yellow,SkiaSharp.SKColors.Gray,SkiaSharp.SKColors.Cyan,
            SkiaSharp.SKColors.Orange,SkiaSharp.SKColors.Purple,SkiaSharp.SKColors.Magenta};
        using(var image=new SkiaSharp.SKBitmap(32,32))
        {
            for(int y=0;y<32;y++)for(int x=0;x<32;x++)
                image.SetPixel(x,y,colors[(y<6?0:y<22?1:2)*3+(x<4?0:x<24?1:2)]);
            using var png=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,asset),png.ToArray());
        }
        byte[] source=File.ReadAllBytes(Path.Combine(directory,asset));
        var picture=new HudImage{Id=Guid.NewGuid(),Text="Frame",Anchor=HudAnchor.TopLeft,OffsetX=0,OffsetY=0,
            Width=100,Height=80,FontSize=16,Color="#FFFFFF",AssetPath=asset};
        var original=HudDocument.Empty with { Images=[picture] };
        var dialog=new HudEditorWindow(original,projectDirectory:directory);
        var opened=dialog.ShowDialog<HudDocument?>(this);
        HudDocument saved;
        try
        {
            await Task.Delay(150);
            T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            Button FindButton(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            Find<CheckBox>("HudNineSlice").IsChecked=true;
            int[] cuts=[4,6,8,10];
            for(int i=0;i<cuts.Length;i++)Find<TextBox>("HudNineSliceMargin"+i).Text=cuts[i].ToString();
            Find<TextBox>("HudNineSliceMargin0").Text="32";
            FindButton("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(dialog.GetVisualDescendants().OfType<HudNineSliceImage>().Any()||
                !dialog.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==EditorLocalization.Get("HudNineSliceInvalid")))
                throw new Exception("Invalid HUD margins accepted");
            Find<TextBox>("HudNineSliceMargin0").Text="4";
            FindButton("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(!dialog.GetVisualDescendants().OfType<HudNineSliceImage>().Any(c=>c.Tag is Guid id&&id==picture.Id&&!c.IsHitTestVisible))
                throw new Exception("HUD nine-slice editor preview");
            CaptureTestWindow(dialog,"hud-nine-slice");
            FindButton("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened)throw new Exception("HUD nine-slice save timeout");
            saved=await opened??throw new Exception("HUD nine-slice save");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
        if(saved.Images.Single().NineSlice!=new HudNineSlice(4,6,8,10)||original.Images[0].NineSlice is not null||
            saved.Images[0].Stretch||!File.ReadAllBytes(Path.Combine(directory,asset)).SequenceEqual(source))
            throw new Exception("HUD nine-slice authoring isolation");
        scene=SceneHud.Write(scene,saved);
        await _projectService.SaveSceneAsync(project,scene);
        var reloaded=await _projectService.LoadMainSceneAsync(project);
        if(SceneHud.Read(reloaded).Images.Single()!=saved.Images.Single())throw new Exception("HUD nine-slice persistence");
        SceneHud.ValidateImageReferences(directory,reloaded);
        // Same renderer adapter used by runtime, with exact source pixels at two viewport sizes.
        using(var bitmap=new Avalonia.Media.Imaging.Bitmap(Path.Combine(directory,asset)))
        {
            foreach(int scale in new[]{1,2})
            {
                var canvas=new HudPreviewCanvas{ReadImage=_=>bitmap};
                canvas.Measure(new Size(960*scale,540*scale));canvas.Arrange(new Rect(0,0,960*scale,540*scale));
                canvas.SetDocument(saved);
                canvas.Measure(new Size(960*scale,540*scale));canvas.Arrange(new Rect(0,0,960*scale,540*scale));
                using var raster=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(960*scale,540*scale));
                raster.Render(canvas);
                using var bytes=new MemoryStream();raster.Save(bytes,new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
                using var pixels=SkiaSharp.SKBitmap.Decode(bytes.ToArray());
                int[] xs=[1,50,98],ys=[1,40,78];
                for(int y=0;y<3;y++)for(int x=0;x<3;x++)
                    if(pixels.GetPixel(xs[x]*scale,ys[y]*scale)!=colors[y*3+x])
                        throw new Exception("HUD nine-slice raster patch mismatch");
                if(pixels.GetPixel(4*scale,6*scale)!=colors[4]||pixels.GetPixel(92*scale,70*scale)!=colors[8])
                    throw new Exception("HUD nine-slice raster boundary mismatch");
            }
        }
        using(var runtime=EngineRuntimeService.StartScene(directory,reloaded.Entities,null,1,SceneMovementKeys.Default,hud:SceneHud.Read(reloaded)))
        {
            var preview=new RuntimePreviewWindow(directory,runtime,SceneCamera.Read(reloaded));preview.Show();
            try
            {
                await Task.Delay(150);preview.Render(runtime.CaptureSnapshot());
                if(!preview.GetVisualDescendants().OfType<HudNineSliceImage>().Any(c=>c.Tag is Guid id&&id==picture.Id))
                    throw new Exception("HUD nine-slice missing from F5");
            }
            finally{preview.Close();}
        }
        // Open the exported scene using the same game entry point; the atlas is HUD-only.
        string runtimeRoot=Path.Combine(root.FullName,"nine-slice-runtime");
        Directory.CreateDirectory(Path.Combine(runtimeRoot,"Engine"));Directory.CreateDirectory(Path.Combine(runtimeRoot,"Editor"));
        foreach(var file in new[]{"Project Forge.exe","Engine/forge_abi.dll","Editor/ProjectForge.Editor.exe"})
            File.WriteAllText(Path.Combine(runtimeRoot,file),"fixture");
        File.WriteAllText(Path.Combine(runtimeRoot,"Engine/runtime-files.txt"),"ProjectForge.Editor.exe");
        string export=Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtimeRoot,root.FullName,project,reloaded))!;
        string data=Path.Combine(export,"Data");
        if(!File.ReadAllBytes(Path.Combine(data,asset)).SequenceEqual(source))throw new Exception("HUD-only frame image missing in export");
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(data,"Project.forgeproj"));
        try
        {
            game.Show();await Task.Delay(150);
            if(!game.GetVisualDescendants().OfType<HudNineSliceImage>().Any(c=>c.Tag is Guid id&&id==picture.Id&&!c.IsHitTestVisible))
                throw new Exception("HUD nine-slice missing from exported game");
        }
        finally{game.Close();}
        try
        {
            using(var smaller=new SkiaSharp.SKBitmap(8,8))
            using(var png=smaller.Encode(SkiaSharp.SKEncodedImageFormat.Png,100))
                File.WriteAllBytes(Path.Combine(directory,asset),png.ToArray());
            bool rejected=false;
            try{SceneHud.ValidateImageReferences(directory,reloaded);}catch(InvalidDataException){rejected=true;}
            if(!rejected)throw new Exception("HUD nine-slice accepted incompatible image before export");
            rejected=false;
            try{_=await ProjectService.ExportGameAsync(runtimeRoot,root.FullName,project,reloaded);}
            catch(InvalidDataException){rejected=true;}
            if(!rejected)throw new Exception("HUD nine-slice exported incompatible replacement");
        }
        finally{File.WriteAllBytes(Path.Combine(directory,asset),source);}
    }

    /// <summary>One-click sample frame creates a uniquely named local resource, a usable sliced HUD element and a cancellable scene draft.</summary>
    private async Task VerifyHudFrameExampleAsync(DirectoryInfo root)
    {
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"HudFrameExample")).FullName;
        string folder=Directory.CreateDirectory(Path.Combine(directory,"Assets","Sprites")).FullName;
        string existing=HudFrameExample.Create(directory);
        byte[] source=File.ReadAllBytes(Path.Combine(directory,existing));
        using(var rendered=SkiaSharp.SKBitmap.Decode(source))
        {
            if(rendered.Width!=96||rendered.Height!=96||rendered.GetPixel(0,0).Alpha!=0||
                rendered.GetPixel(48,48).Alpha!=255||!HudFrameExample.Margins.Fits(rendered.Width,rendered.Height))
                throw new Exception("HUD example frame artwork");
        }
        // A cancelled scene edit leaves its explicitly created PNG but never changes the original HUD.
        var original=HudDocument.Empty;
        var cancelled=new HudEditorWindow(original,projectDirectory:directory);
        var cancelTask=cancelled.ShowDialog<HudDocument?>(this);
        try
        {
            await Task.Delay(150);
            var button=cancelled.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="HudAddFrame");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(!cancelled.GetVisualDescendants().OfType<HudNineSliceImage>().Any()||
                Directory.GetFiles(folder).Length!=2)throw new Exception("HUD sample frame not created");
            cancelled.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("Cancel"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(cancelTask,Task.Delay(5000))!=cancelTask||await cancelTask is not null||
                original.Images.Length!=0||Directory.GetFiles(folder).Length!=2)
                throw new Exception("HUD sample cancel semantics");
        }
        finally{if(cancelled.IsVisible)cancelled.Close(null);await cancelTask;}
        var dialog=new HudEditorWindow(original,projectDirectory:directory);
        var opened=dialog.ShowDialog<HudDocument?>(this);
        try
        {
            await Task.Delay(150);
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="HudAddFrame").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(!dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="HudNineSlice").IsChecked.GetValueOrDefault()||
                !dialog.GetVisualDescendants().OfType<HudNineSliceImage>().Any())
                throw new Exception("HUD sample frame not selected");
            CaptureTestWindow(dialog,"hud-frame-example");
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("SaveNow"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} saved||saved.Images.Length!=1||
                saved.Images[0].NineSlice!=HudFrameExample.Margins||saved.Images[0].AssetPath==existing||
                ProjectSpritePath.Resolve(directory,saved.Images[0].AssetPath) is null||Directory.GetFiles(folder).Length!=3||
                !File.ReadAllBytes(Path.Combine(directory,existing)).SequenceEqual(source))
                throw new Exception("HUD sample frame did not save isolated new asset");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);await opened;}
        bool rejected=false;
        using(var png=HudFrameExample.Encode())
            try{_=GeneratedSpriteFile.Create(directory,"../outside",png);}catch(InvalidDataException){rejected=true;}
        if(!rejected||Directory.GetFiles(folder).Length!=3)throw new Exception("Generated sample invalid stem accepted");
    }

    /// <summary>Trial ambient and source settings in the actual F5 preview, then independently transfer only explicitly selected authoring fields.</summary>
    private async Task VerifyRuntimeFrameProfilerAsync(DirectoryInfo root)
    {
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"RuntimeFrameProfiler")).FullName;
        var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Profiler"},ForgeTransform2D.Default);
        var scene=new ForgeSceneManifest{SceneId=Guid.NewGuid(),Name="Profiler",Entities=[entity]};
        using var runtime=EngineRuntimeService.StartScene(directory,scene.Entities,entity,180,SceneMovementKeys.Default);
        var preview=new RuntimePreviewWindow(directory,runtime,SceneCamera.Default);
        preview.EnablePoseComparison(scene);preview.Show();
        try
        {
            await Task.Delay(100);
            var button=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimeFrameProfiler");
            if(!button.IsVisible)throw new Exception("F5 profiler is hidden");
            async Task<RuntimeFrameProfilerWindow> Open()
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
                return preview.OwnedWindows.OfType<RuntimeFrameProfilerWindow>().Single(w=>w.IsVisible);
            }
            var window=await Open();
            T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            long start=System.Diagnostics.Stopwatch.GetTimestamp(),quarter=System.Diagnostics.Stopwatch.Frequency/4+1;
            var entities=runtime.CaptureSnapshot().ToArray();
            void Frame(int n,double update=2,double view=4,bool clock=true)
            {preview.Render(entities,frameTick:clock,frameTimestamp:start+n*quarter);preview.RecordFrameWork(update,view);}
            Frame(0);Frame(1);Frame(1,99,99,false);Frame(2);
            var rows=Find<ListBox>("ProfilerRows");
            if(rows.Items.Count!=1||!Find<TextBlock>("ProfilerLatest").Text!.Contains("4"))throw new Exception("F5 profiler sample without HUD");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(preview.OwnedWindows.OfType<RuntimeFrameProfilerWindow>().Count(w=>w.IsVisible)!=1)throw new Exception("Duplicate profiler");
            preview.SetPlaybackState(true);Frame(8);Frame(12);
            if(rows.Items.Count!=1||Find<TextBlock>("ProfilerStatus").Text!=EditorLocalization.Get("FrameProfilerPaused"))
                throw new Exception("Profiler did not retain history across pause");
            preview.SetPlaybackState(false);Frame(20);Frame(21);Frame(22);
            if(rows.Items.Count!=2||Find<TextBlock>("ProfilerStatus").Text!=EditorLocalization.Get("FrameProfilerRunning"))
                throw new Exception("Profiler pause gap included or sample missing");
            var detail=Find<TextBlock>("ProfilerDetail");
            if(detail.Text?.Contains("#2 ·")!=true||detail.Text.Contains("2/2")!=true)throw new Exception("Completed F5 view stage detail missing: "+detail.Text);
            rows.SelectedIndex=1;await Task.Delay(60);
            if(detail.Text?.StartsWith("#1 ·")!=true)throw new Exception("Profiler historical stage selection");
            Frame(23);Frame(24);
            if(rows.Items.Count!=3||detail.Text?.StartsWith("#1 ·")!=true)throw new Exception("Profiler selection was not pinned across new samples");
            Find<Button>("ProfilerFollowLatest").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(detail.Text?.StartsWith("#3 ·")!=true||rows.SelectedIndex!=-1)throw new Exception("Profiler follow latest");
            await Task.Delay(100);
            if(!rows.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.StartsWith("#1 · FPS")==true))throw new Exception("Profiler history not visually rendered");
            CaptureTestWindow(window,"runtime-frame-profiler");
            Find<Button>("ProfilerClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(rows.Items.Count!=0||Find<TextBlock>("ProfilerLatest").Text!=EditorLocalization.Get("FrameProfilerEmpty"))
                throw new Exception("Profiler clear not reflected");
            window.Close();Frame(26);Frame(28);Frame(30);
            window=await Open();
            if(Find<ListBox>("ProfilerRows").Items.Count!=0||!runtime.CaptureSnapshot().SequenceEqual(entities))
                throw new Exception("Profiler closed state or world mutation");
            preview.Close();
            if(window.IsVisible)throw new Exception("Preview leaked profiler");
        }
        finally{if(preview.IsVisible)preview.Close();}
        runtime.Dispose();
        using var other=EngineRuntimeService.StartScene(directory,scene.Entities,entity,180,SceneMovementKeys.Default);
        var unconfigured=new RuntimePreviewWindow(directory,other,SceneCamera.Default);
        unconfigured.Show();try
        {
            if(unconfigured.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimeFrameProfiler").IsVisible)
                throw new Exception("Profiler visible without normal F5 configuration");
        }finally{unconfigured.Close();}
    }

    private async Task VerifyRuntimeLightingTrialAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Runtime lighting trial");await ShowProjectAsync(project);
        var original=PointLight2D.Default;
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new(x,0,15,1,1));
        var first=SceneLighting2D.Write(new SceneSpritePresentation(80,100,100).Write(Entity("Фонарь",-100)),original);
        var second=SceneLighting2D.Write(Entity("Скрытый источник",100),original with{Radius=200});
        _currentScene=SceneLighting2D.WriteAmbient(_currentScene! with{Entities=[first,second]},80);ResetHistory();RefreshHierarchy(first.Id);
        var baseline=_currentScene;
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            var preview=_runtimePreview!;var runtime=_runtimeService!;await Task.Delay(150);
            var button=preview.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="RuntimeLightingTrial");
            var ambientTarget=new RuntimeLightingTrialTarget(null);var sourceTarget=new RuntimeLightingTrialTarget(first.Id);
            if(button.IsEnabled||runtime.TryReadPreviewTrialLighting(ambientTarget,out _))throw new Exception("Lighting trial available while running");
            OnPauseRuntimeClick(null,new RoutedEventArgs());await Task.Delay(60);
            runtime.SetPreviewVisibility(second.Id,false);preview.Render(runtime.CaptureSnapshot());
            var snapshot=runtime.CaptureSnapshot();var baselineLight=runtime.CaptureLightingComparison();
            async Task<RuntimeLightingTrialWindow> Open()
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
                return preview.OwnedWindows.OfType<RuntimeLightingTrialWindow>().Single(w=>w.IsVisible);
            }
            T Find<T>(RuntimeLightingTrialWindow window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            var cancelled=await Open();
            Find<TextBox>(cancelled,"RuntimeLightingTrialAmbient").Text="101";await Task.Delay(60);
            if(Find<Button>(cancelled,"RuntimeLightingTrialApply").IsEnabled)throw new Exception("Invalid ambient accepted");
            Find<Button>(cancelled,"RuntimeLightingTrialCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(runtime.AmbientLight!=80||runtime.PreviewTrialLightingHistoryTarget(false)!=null)throw new Exception("Cancelled ambient changed runtime");
            var ambientDialog=await Open();
            Find<TextBox>(ambientDialog,"RuntimeLightingTrialAmbient").Text="35";await Task.Delay(60);
            Find<Button>(ambientDialog,"RuntimeLightingTrialApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(runtime.AmbientLight!=35||runtime.PreviewTrialLightingHistoryTarget(false)!=ambientTarget||_history.CanUndo||_currentScene!=baseline)
                throw new Exception("Ambient trial authoring/history independence");
            Point Center(Guid id){var m=preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==id);return new(Canvas.GetLeft(m)+m.Width/2,Canvas.GetTop(m)+m.Height/2);}
            MenuItem Action(string key)=>preview.BuildPreviewMenu(new Point(-1,-1)).Items.OfType<MenuItem>().Single(c=>Equals(c.Header,EditorLocalization.Get(key)));
            var context=preview.BuildPreviewMenu(Center(first.Id)).Items.OfType<MenuItem>().Single(c=>Equals(c.Header,EditorLocalization.Get("RuntimeLightingTrialTitle")));
            context.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimeLightingTrialWindow>().Single(w=>w.IsVisible);
            try
            {
                var list=Find<ListBox>(dialog,"RuntimeLightingTrialRows");
                if((list.SelectedItem as RuntimeLightingTrialWindow.Choice)?.Target!=sourceTarget||
                    !list.Items.OfType<RuntimeLightingTrialWindow.Choice>().Any(c=>c.Target.Light==second.Id&&c.State.Light?.Visible==false))
                    throw new Exception("Lighting trial context UUID or hidden catalog");
                Find<TextBox>(dialog,"RuntimeLightingTrialField0").Text="15";await Task.Delay(60);
                if(Find<Button>(dialog,"RuntimeLightingTrialApply").IsEnabled)throw new Exception("Invalid radius accepted");
                Find<TextBox>(dialog,"RuntimeLightingTrialField0").Text="350";
                Find<TextBox>(dialog,"RuntimeLightingTrialField1").Text="45";
                Find<TextBox>(dialog,"RuntimeLightingTrialField2").Text="#123456";
                Find<TextBox>(dialog,"RuntimeLightingTrialField3").Text="80";
                Find<TextBox>(dialog,"RuntimeLightingTrialField4").Text="90";await Task.Delay(60);
                if(!Find<Button>(dialog,"RuntimeLightingTrialApply").IsEnabled)throw new Exception("Valid lighting draft rejected");
                CaptureTestWindow(dialog,"runtime-lighting-trial");Find<Button>(dialog,"RuntimeLightingTrialApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expected=new PointLight2D(350,45,0x123456,80,90);
            var live=runtime.CaptureLightingComparison();
            if(live.Ambient!=35||live.Lights[first.Id]!=new RuntimeLightValue(expected,true)||
                live.Lights[second.Id]!=baselineLight.Lights[second.Id]||!runtime.CaptureSnapshot().SequenceEqual(snapshot)||
                runtime.PreviewTrialLightingHistoryTarget(false)!=sourceTarget||_currentScene!=baseline||_history.CanUndo)
                throw new Exception("Source trial altered pose/visibility/authoring or unrelated light");
            _fixedObjects.Add(first.Id);
            if(Action("RuntimeLightingTrialUndo").IsEnabled)throw new Exception("Locked source undo active");
            _fixedObjects.Remove(first.Id);
            Action("RuntimeLightingTrialUndo").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(runtime.CaptureLightingComparison().Lights[first.Id].Settings!=original||runtime.AmbientLight!=35||
                runtime.PreviewTrialLightingHistoryTarget(false)!=ambientTarget)throw new Exception("Lighting chronological source undo");
            Action("RuntimeLightingTrialUndo").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(runtime.AmbientLight!=80||runtime.PreviewTrialLightingHistoryTarget(false)!=null)throw new Exception("Lighting ambient undo");
            Action("RuntimeLightingTrialRedo").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Action("RuntimeLightingTrialRedo").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(runtime.AmbientLight!=35||runtime.CaptureLightingComparison().Lights[first.Id].Settings!=expected)
                throw new Exception("Lighting redo order");
            var request=new RuntimeLightingTransfer(new(80,35),[new(first.Id,original,new(expected,true),RuntimeLightFields.Intensity)]);
            if(ApplyCapturedRuntimeLighting(project,baseline,runtime,request)!=RuntimePoseTransferResult.Applied||
                SceneLighting2D.Ambient(_currentScene)!=35||SceneLighting2D.Read(_currentScene!.Entities[0])!=original with{Intensity=45}||
                runtime.CaptureLightingComparison().Lights[first.Id].Settings!=expected)
                throw new Exception("Lighting trial and independent authoring transfer");
            MoveHistory(false);if(_currentScene!=baseline||_history.CanUndo)throw new Exception("Lighting transfer undo independent from trial");
            var hiddenTarget=new RuntimeLightingTrialTarget(second.Id);
            if(!runtime.TryReadPreviewTrialLighting(hiddenTarget,out var hidden)||hidden.Light is not {} hiddenLight||hiddenLight.Visible||
                runtime.TryApplyPreviewTrialLighting(new(hiddenTarget,hidden,new(null,hiddenLight with{Visible=true})))||
                !runtime.TryApplyPreviewTrialLighting(new(hiddenTarget,hidden,new(null,hiddenLight with{Settings=hiddenLight.Settings with{Intensity=0}}))))
                throw new Exception("Hidden source trial visibility guard");
            OnStepRuntimeClick(null,new RoutedEventArgs());
            if(runtime.PreviewTrialLightingHistoryTarget(false)!=null||runtime.PreviewTrialLightingHistoryTarget(true)!=null)
                throw new Exception("Lighting trial history survived step");
            if(!runtime.TryReadPreviewTrialLighting(ambientTarget,out var prior)||!runtime.TryApplyPreviewTrialLighting(new(ambientTarget,prior,prior))||
                runtime.PreviewTrialLightingHistoryTarget(false)!=null)throw new Exception("Lighting no-op added history");
            var state=prior;
            for(int i=0;i<35;i++)
            {
                var next=new RuntimeLightingTrialState(50+i,null);
                if(!runtime.TryApplyPreviewTrialLighting(new(ambientTarget,state,next)))throw new Exception("Lighting trial limit fixture");
                state=next;
            }
            if(runtime.TryApplyPreviewTrialLighting(new(ambientTarget,prior,state)))throw new Exception("Stale ambient accepted");
            for(int i=0;i<32;i++)if(!runtime.TryMovePreviewTrialLighting(false))throw new Exception("Lighting trial limit undo");
            if(runtime.TryMovePreviewTrialLighting(false)||runtime.AmbientLight!=52)throw new Exception("Lighting history exceeded 32");
            OnPauseRuntimeClick(null,new RoutedEventArgs());
            if(button.IsEnabled||runtime.PreviewTrialLightingHistoryTarget(true)!=null||_currentScene!=baseline)
                throw new Exception("Lighting trial history survived resume");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Compare graph-driven ambient and point lights in the real F5 window, then transfer marked fields with one authoring undo.</summary>
    private async Task VerifyRuntimeLightingComparisonAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Runtime lighting comparison");await ShowProjectAsync(project);
        ForgeSceneEntity Entity(string name,double x,bool enabled=true)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new(x,0,15,1,1));
        var original=PointLight2D.Default;var first=SceneLighting2D.Write(new SceneSpritePresentation(80,100,100).Write(Entity("Фонарь",-100)),original);
        var second=SceneLighting2D.Write(Entity("Скрытый свет",100),original with{Radius=200});
        var disabled=SceneLighting2D.Write(Entity("Отключённый свет",250,false),original);
        var other=Entity("Другое",400);
        _currentScene=SceneLighting2D.WriteAmbient(_currentScene! with{Entities=[first,second,disabled,other]},80);
        ResetHistory();RefreshHierarchy(first.Id);var baseline=_currentScene;
        var draft=SceneGraphDraft.Create("Lighting compare",[],sceneEntities:ProjectService.GraphEntities(baseline),sceneLights:ProjectService.GraphLights(baseline));
        Guid previous=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        foreach(var (type,id,value) in new (string,Guid?,int)[]{
            (GraphNodeTypes.SetAmbientLight,null,35),(GraphNodeTypes.SetLightRadius,first.Id,300),
            (GraphNodeTypes.SetLightIntensity,first.Id,40),(GraphNodeTypes.SetLightColor,first.Id,0x123456),
            (GraphNodeTypes.SetLightTint,first.Id,70),(GraphNodeTypes.SetLightCone,first.Id,90),(GraphNodeTypes.SetLightRadius,second.Id,350)})
        {
            var node=draft.AddNode(type,200,0);draft.SetProperties(node,"",id,value);draft.Connect(previous,"out",node);previous=node;
        }
        draft.Connect(previous,"out",draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        _runtimeGraphs=new(){[baseline.SceneId]=new SceneGraphAsset(draft.Document,[],draft.Compile())};
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            var preview=_runtimePreview!;var runtime=_runtimeService!;await Task.Delay(150);
            var button=preview.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="RuntimeLightingComparison");
            if(button.IsEnabled||!button.IsVisible)throw new Exception("Lighting compare available while running");
            OnPauseRuntimeClick(null,new RoutedEventArgs());await Task.Delay(60);
            runtime.SetPreviewVisibility(second.Id,false);preview.Render(runtime.CaptureSnapshot());
            var snapshot=runtime.CaptureSnapshot();var live=runtime.CaptureLightingComparison();
            var source=RuntimeLightingComparison.Baseline(baseline);var rows=RuntimeLightingComparison.Compare(source,live);
            var value=original with{Radius=300,Intensity=40,Rgb=0x123456,Tint=70,ConeDegrees=90};
            if(live.Ambient!=35||rows[0].Live!=new RuntimeLightValue(value,true)||
                rows[1].Live!=new RuntimeLightValue(original with{Radius=350},false)||rows[2].Status!=RuntimePoseStatus.Disabled||
                rows.Take(2).Any(r=>r.Status!=RuntimePoseStatus.Changed)||runtime.InspectLogic()?.Error is not null||!button.IsEnabled)
                throw new Exception("Lighting compare graph values/visibility");
            var missing=SceneLighting2D.Write(Entity("Missing",600),original);
            var extended=RuntimeLightingComparison.Compare(RuntimeLightingComparison.Baseline(baseline with{Entities=[..baseline.Entities,missing]}),live);
            if(extended[^1].Status!=RuntimePoseStatus.Missing||extended[^1].Live.HasValue)
                throw new Exception("Missing source must not invent settings");
            var a=new RuntimeLightTransfer(first.Id,original,rows[0].Live!.Value,RuntimeLightFields.Intensity|RuntimeLightFields.Rgb);
            var b=new RuntimeLightTransfer(second.Id,original with{Radius=200},rows[1].Live!.Value,RuntimeLightFields.Radius);
            var request=new RuntimeLightingTransfer(new(80,35),[a,b]);
            if(RuntimeLightingComparison.Available(original,value)!=RuntimeLightFields.All||
                RuntimeLightingComparison.TryPlan(original with{Intensity=55},a,out _)||
                RuntimeLightingComparison.TryPlan(original,a with{Fields=(RuntimeLightFields)32},out _)||
                RuntimeLightingComparison.TryPlanAmbient(70,request.Ambient!,out _))
                throw new Exception("Lighting transfer pure stale/unknown guards");
            var authoredFirst=SceneLighting2D.Write(first,original with{Radius=220});
            _currentScene=baseline with{Entities=[authoredFirst,second,disabled,other]};var before=_currentScene;
            RuntimePoseTransferResult Apply(RuntimeLightingTransfer draft)=>ApplyCapturedRuntimeLighting(project,baseline,runtime,draft);
            _fixedObjects.Add(second.Id);
            if(Apply(request)!=RuntimePoseTransferResult.Rejected||_currentScene!=before||_history.CanUndo)
                throw new Exception("Locked light should reject ambient and entire batch");
            _fixedObjects.Remove(second.Id);
            if(Apply(request with{Ambient=new(80,36)})!=RuntimePoseTransferResult.Rejected||Apply(request with{Lights=[a,a]})!=RuntimePoseTransferResult.Rejected||
                Apply(request with{Lights=[a with{Live=a.Live with{Visible=false}},b]})!=RuntimePoseTransferResult.Rejected||
                _currentScene!=before||_history.CanUndo)throw new Exception("Lighting batch stale or duplicate accepted");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimeLightingComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var list=Find<ListBox>("RuntimeLightingRows");var search=Find<TextBox>("RuntimeLightingSearch");var submit=Find<Button>("RuntimeLightingTransfer");
                if(list.Items.Count!=3||submit.IsEnabled||!Find<CheckBox>("RuntimeLightingTakeAmbient").IsEnabled)
                    throw new Exception("Lighting ambient/change filter");
                Find<CheckBox>("RuntimeLightingTakeAmbient").IsChecked=true;
                search.Text=first.Id.ToString("D");await Task.Delay(60);
                var details=Find<Grid>("RuntimeLightingDetail");
                string? Cell(int row,int column)=>details.Children.OfType<TextBlock>().Single(c=>Grid.GetRow(c)==row&&Grid.GetColumn(c)==column).Text;
                if(list.Items.Count!=1||Cell(3,1)!="90%"||Cell(3,2)!="40%"||Cell(4,2)!="#123456"||Cell(6,2)!="90°")
                    throw new Exception("Light inspector did not show exact values");
                Find<CheckBox>("RuntimeLightingTake1").IsChecked=true;Find<CheckBox>("RuntimeLightingTake2").IsChecked=true;
                search.Text=second.Id.ToString("D");await Task.Delay(60);
                if(Cell(1,2)!=EditorLocalization.Get("RuntimeAppearanceNo")||!Find<CheckBox>("RuntimeLightingTake0").IsEnabled)
                    throw new Exception("Hidden source settings not inspectable");
                Find<CheckBox>("RuntimeLightingTake0").IsChecked=true;
                search.Text=disabled.Id.ToString("D");Find<CheckBox>("RuntimeLightingOnlyChanged").IsChecked=false;await Task.Delay(60);
                if(list.Items.Count!=1||Cell(2,2)!="—"||Find<CheckBox>("RuntimeLightingTake0").IsEnabled)
                    throw new Exception("Disabled light invented live value");
                search.Text="";Find<CheckBox>("RuntimeLightingOnlyMarked").IsChecked=true;await Task.Delay(60);
                if(list.Items.Count!=3||submit.Content?.ToString()!=EditorLocalization.Format("RuntimePoseTransferBatch",3))
                    throw new Exception("Lighting marks lost across search");
                CaptureTestWindow(dialog,"runtime-lighting-compare");submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expectedA=original with{Radius=220,Intensity=40,Rgb=0x123456};
            if(SceneLighting2D.Ambient(_currentScene)!=35||SceneLighting2D.Read(_currentScene!.Entities[0])!=expectedA||
                SceneLighting2D.Read(_currentScene.Entities[1])!=original with{Radius=350}||
                ForgeSceneTransform2D.Read(_currentScene.Entities[0])!=ForgeSceneTransform2D.Read(first)||
                SceneSpritePresentation.Read(_currentScene.Entities[0])!=SceneSpritePresentation.Read(first)||
                _currentScene.Entities[2]!=disabled||_currentScene.Entities[3]!=other||!_history.CanUndo||
                !runtime.CaptureSnapshot().SequenceEqual(snapshot)||runtime.CaptureLightingComparison().Ambient!=live.Ambient||
                !runtime.CaptureLightingComparison().Lights.OrderBy(p=>p.Key).SequenceEqual(live.Lights.OrderBy(p=>p.Key)))
                throw new Exception("Lighting transfer did not preserve source pose, unmarked values, scene objects or simulation");
            MoveHistory(false);
            if(_currentScene!=before||_history.CanUndo||!_history.CanRedo)throw new Exception("Ambient + sources must have exactly one undo");
            MoveHistory(true);
            if(Apply(request)!=RuntimePoseTransferResult.Unchanged||SceneLighting2D.Read(_currentScene!.Entities[0])!=expectedA)
                throw new Exception("Lighting repeat/redo");
            var marker=preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==first.Id);
            var point=new Point(Canvas.GetLeft(marker)+marker.Width/2,Canvas.GetTop(marker)+marker.Height/2);
            var inspect=preview.BuildPreviewMenu(point).Items.OfType<MenuItem>().Single(c=>Equals(c.Header,EditorLocalization.Get("RuntimeLightingInspectObject")));
            inspect.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(100);
            var context=preview.OwnedWindows.OfType<RuntimeLightingComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                if(context.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="RuntimeLightingSearch").Text!=first.Id.ToString("D"))
                    throw new Exception("Lighting context did not select the rendered source UUID");
            }
            finally{context.Close();}
            OnPauseRuntimeClick(null,new RoutedEventArgs());
            if(button.IsEnabled||Apply(request)!=RuntimePoseTransferResult.Rejected)throw new Exception("Lighting transfer available after resume");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Visual trial changes only the paused live presentation, with exact nullable snapshots and independent undo/redo.</summary>
    private async Task VerifyRuntimeAppearanceTrialAsync(DirectoryInfo root)
    {
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Trial surface",Opacity=80,Tint="#AABBCC",Blend=1};
        var project=(await _projectService.CreateAsync(root.FullName,"Runtime appearance trial")) with{Materials=[material]};
        await ShowProjectAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new(x,0,0,1,1));
        var free=Entity("Свободный",-100);var linked=SceneMaterials.Assign(Entity("Материал",100),material);
        _currentScene=_currentScene! with{Entities=[free,linked]};ResetHistory();RefreshHierarchy(free.Id);
        var baseline=_currentScene;
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            var runtime=_runtimeService!;var preview=_runtimePreview!;await Task.Delay(150);
            Point Center(Guid id){var m=preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==id);return new(Canvas.GetLeft(m)+m.Width/2,Canvas.GetTop(m)+m.Height/2);}
            MenuItem? Action(Point point,string key)=>preview.BuildPreviewMenu(point).Items.OfType<MenuItem>().SingleOrDefault(c=>Equals(c.Header,EditorLocalization.Get(key)));
            if(runtime.CanEditPreviewTrialAppearance(free.Id)||Action(Center(free.Id),"RuntimeAppearanceTrialTitle") is not null)
                throw new Exception("Appearance trial enabled while running");
            OnPauseRuntimeClick(null,new RoutedEventArgs());await Task.Delay(100);preview.Render(runtime.CaptureSnapshot());
            var snapshot=runtime.CaptureSnapshot();
            if(!runtime.TryReadPreviewTrialAppearance(free.Id,out var prior)||prior.HasValue)throw new Exception("Expected optional default appearance");
            var point=Center(free.Id);
            async Task<RuntimeAppearanceTrialWindow> Open(Point at)
            {
                var action=Action(at,"RuntimeAppearanceTrialTitle")??throw new Exception("Appearance trial context missing");
                if(!action.IsEnabled)throw new Exception("Appearance trial unexpectedly disabled");
                action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(80);
                return preview.OwnedWindows.OfType<RuntimeAppearanceTrialWindow>().Single(w=>w.IsVisible);
            }
            var cancel=await Open(point);
            cancel.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="RuntimeAppearanceTrialOpacity").Text="101";await Task.Delay(60);
            if(cancel.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="RuntimeAppearanceTrialApply").IsEnabled)
                throw new Exception("Invalid alpha accepted");
            cancel.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="RuntimeAppearanceTrialCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if(!runtime.CaptureSnapshot().SequenceEqual(snapshot)||runtime.PreviewTrialAppearanceHistoryTarget(false)!=null)
                throw new Exception("Cancelled visual trial mutated live state");
            var dialog=await Open(point);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                Find<TextBox>("RuntimeAppearanceTrialOpacity").Text="40";
                Find<TextBox>("RuntimeAppearanceTrialTint").Text="#XYZ000";await Task.Delay(60);
                if(Find<Button>("RuntimeAppearanceTrialApply").IsEnabled)throw new Exception("Invalid tint accepted");
                Find<TextBox>("RuntimeAppearanceTrialTint").Text="#123456";
                Find<CheckBox>("RuntimeAppearanceTrialMirrorX").IsChecked=true;await Task.Delay(60);
                if(!Find<Button>("RuntimeAppearanceTrialApply").IsEnabled)throw new Exception("Valid appearance draft rejected");
                CaptureTestWindow(dialog,"runtime-appearance-trial");
                Find<Button>("RuntimeAppearanceTrialApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(80);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expected=SceneSpritePresentation.Default with{OpacityPercent=40,TintRgb=0x123456,MirrorFlags=1};
            var current=runtime.CaptureSnapshot();
            if(current.Single(e=>e.Id==free.Id).Presentation!=expected||
                current.Single(e=>e.Id==linked.Id)!=snapshot.Single(e=>e.Id==linked.Id)||
                current.Single(e=>e.Id==free.Id).Transform!=snapshot.Single(e=>e.Id==free.Id).Transform||
                _currentScene!=baseline||_history.CanUndo||runtime.PreviewTrialAppearanceHistoryTarget(false)!=free.Id)
                throw new Exception("Appearance trial changed authoring, another object or pose");
            var undo=Action(new Point(-1,-1),"RuntimeAppearanceTrialUndo")??throw new Exception("Appearance undo command missing");
            undo.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if(!runtime.CaptureSnapshot().SequenceEqual(snapshot)||runtime.PreviewTrialAppearanceHistoryTarget(false)!=null)
                throw new Exception("Visual undo failed to restore exact optional presentation");
            var redo=Action(new Point(-1,-1),"RuntimeAppearanceTrialRedo")!;
            redo.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));if(runtime.CaptureSnapshot().Single(e=>e.Id==free.Id).Presentation!=expected)
                throw new Exception("Appearance redo failed");
            _fixedObjects.Add(free.Id);
            if(Action(new Point(-1,-1),"RuntimeAppearanceTrialUndo")!.IsEnabled)throw new Exception("Locked visual undo enabled");
            _fixedObjects.Remove(free.Id);
            if(runtime.TryApplyPreviewTrialAppearance(free.Id,expected,expected with{RenderLayer=10}))
                throw new Exception("Unapproved layer change accepted");
            if(!runtime.TryReadPreviewTrialAppearance(linked.Id,out var linkedBefore)||linkedBefore is not {} linkedValue||
                !runtime.TryApplyPreviewTrialAppearance(linked.Id,linkedBefore,linkedValue with{OpacityPercent=0,TintRgb=0x222222})||
                runtime.CaptureSnapshot().Single(e=>e.Id==linked.Id).Presentation?.OpacityPercent!=0||
                SceneSpritePresentation.Read(linked)!=linkedBefore||project.Materials.Single()!=material)
                throw new Exception("Linked trial must be local-only");
            if(!runtime.TryMovePreviewTrialAppearance(false)||runtime.CaptureSnapshot().Single(e=>e.Id==linked.Id).Presentation!=linkedBefore)
                throw new Exception("Zero opacity trial undo failed");
            OnStepRuntimeClick(null,new RoutedEventArgs());
            if(runtime.PreviewTrialAppearanceHistoryTarget(false)!=null||runtime.PreviewTrialAppearanceHistoryTarget(true)!=null||
                runtime.TryMovePreviewTrialAppearance(false))throw new Exception("Appearance history survived step");
            if(!runtime.TryApplyPreviewTrialAppearance(free.Id,expected,expected)||runtime.PreviewTrialAppearanceHistoryTarget(false)!=null)
                throw new Exception("No-op appearance trial created history");
            var value=expected;
            for(int i=0;i<35;i++)
            {
                var next=value with{OpacityPercent=60+i};
                if(!runtime.TryApplyPreviewTrialAppearance(free.Id,value,next))throw new Exception("Trial history limit fixture");
                value=next;
            }
            if(runtime.TryApplyPreviewTrialAppearance(free.Id,expected,value)||!runtime.TryReadPreviewTrialAppearance(free.Id,out var final)||final!=value)
                throw new Exception("Stale trial accepted");
            for(int i=0;i<32;i++)if(!runtime.TryMovePreviewTrialAppearance(false))throw new Exception("Trial history undo limit");
            if(runtime.TryMovePreviewTrialAppearance(false)||!runtime.TryReadPreviewTrialAppearance(free.Id,out var oldest)||oldest?.OpacityPercent!=62)
                throw new Exception("Trial history exceeds 32 entries");
            OnPauseRuntimeClick(null,new RoutedEventArgs());
            if(runtime.CanEditPreviewTrialAppearance(free.Id)||runtime.PreviewTrialAppearanceHistoryTarget(false)!=null||_currentScene!=baseline)
                throw new Exception("Appearance history survived resume or authored scene changed");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Transfer explicit appearance marks from a real graph-driven F5 world, preserving material ownership and one authoring undo.</summary>
    private async Task VerifyRuntimeAppearanceTransferAsync(DirectoryInfo root)
    {
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Linked",Tint="#AABBCC",Opacity=80,Blend=1};
        var project=(await _projectService.CreateAsync(root.FullName,"Runtime appearance transfer")) with{Materials=[material]};
        await ShowProjectAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new(x,0,0,1,1));
        var appearance=new SceneSpritePresentation(70,50,120,4,-3,0,0xCCDDFF);
        var first=appearance.Write(Entity("Свободный",-100));
        var linked=SceneMaterials.Assign(Entity("Материал",100),material);
        var other=Entity("Другое",300);
        _currentScene=_currentScene! with{Entities=[first,linked,other]};ResetHistory();RefreshHierarchy(first.Id);
        var baseline=_currentScene;
        var draft=SceneGraphDraft.Create("Transfer appearance",[],sceneEntities:ProjectService.GraphEntities(baseline));
        Guid previous=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        foreach(var (entity,alpha,rgb) in new[]{(first,30,0x123456),(linked,40,0x654321)})
        {
            foreach(var (type,value) in new[]{(GraphNodeTypes.SetOpacity,alpha),(GraphNodeTypes.SetTint,rgb),(GraphNodeTypes.SetMirror,3)})
            {
                var node=draft.AddNode(type,200,0);draft.SetProperties(node,"",entity.Id,value);
                draft.Connect(previous,"out",node);previous=node;
            }
        }
        draft.Connect(previous,"out",draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        _runtimeGraphs=new(){[baseline.SceneId]=new SceneGraphAsset(draft.Document,[],draft.Compile())};
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            OnPauseRuntimeClick(null,new RoutedEventArgs());await Task.Delay(150);
            var runtime=_runtimeService!;var preview=_runtimePreview!;var snapshot=runtime.CaptureSnapshot();
            var rows=RuntimeAppearanceComparison.Compare(RuntimeAppearanceComparison.Baseline(baseline.Entities),snapshot);
            var a=rows.Single(r=>r.Source.Id==first.Id);var b=rows.Single(r=>r.Source.Id==linked.Id);
            var requestA=new RuntimeAppearanceTransfer(first.Id,a.Source.Value,a.Live!.Value,RuntimeAppearanceFields.Opacity|RuntimeAppearanceFields.MirrorX);
            var requestB=new RuntimeAppearanceTransfer(linked.Id,b.Source.Value,b.Live!.Value,RuntimeAppearanceFields.MirrorY);
            if(RuntimeAppearanceTransferPlan.Available(a.Source.Value,a.Live.Value)!=RuntimeAppearanceFields.All||
                RuntimeAppearanceTransferPlan.Available(b.Source.Value,b.Live.Value)!=(RuntimeAppearanceFields.MirrorX|RuntimeAppearanceFields.MirrorY)||
                RuntimeAppearanceTransferPlan.TryPlan(appearance,false,requestA with{Fields=(RuntimeAppearanceFields)16},out _)||
                RuntimeAppearanceTransferPlan.TryPlan(appearance with{OpacityPercent=50},false,requestA,out _)||
                RuntimeAppearanceTransferPlan.TryPlan(b.Source.Value.Presentation,true,requestB with{Fields=RuntimeAppearanceFields.Opacity},out _))
                throw new Exception("Appearance transfer pure plan material/unknown/stale protections");
            var authoredOther=appearance with{RenderLayer=7,MirrorFlags=2};
            _currentScene=baseline with{Entities=[authoredOther.Write(first),linked,other]};var before=_currentScene;
            RuntimePoseTransferResult Apply(params RuntimeAppearanceTransfer[] requests)=>ApplyCapturedRuntimeAppearances(project,baseline,runtime,requests);
            if(Apply(requestA,requestB with{Fields=RuntimeAppearanceFields.Tint})!=RuntimePoseTransferResult.Rejected||
                Apply(requestA,requestA)!=RuntimePoseTransferResult.Rejected||
                Apply(requestA with{Live=requestA.Live with{Presentation=requestA.Live.Presentation with{OpacityPercent=31}}})!=RuntimePoseTransferResult.Rejected||
                _currentScene!=before||_history.CanUndo)
                throw new Exception("Appearance batch invalid material/duplicate/stale snapshot atomicity");
            _fixedObjects.Add(linked.Id);
            if(Apply(requestA,requestB)!=RuntimePoseTransferResult.Rejected||_currentScene!=before||_history.CanUndo)
                throw new Exception("Appearance batch locked object atomicity");
            _fixedObjects.Remove(linked.Id);
            _currentScene=before with{Entities=[before.Entities[0],SceneMaterials.Assign(linked,material with{Id=Guid.NewGuid()}),other]};
            if(Apply(requestA,requestB)!=RuntimePoseTransferResult.Rejected||_history.CanUndo)
                throw new Exception("Changed material identity accepted");
            _currentScene=before;
            var button=preview.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="RuntimeAppearanceComparison");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimeAppearanceComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var search=Find<TextBox>("RuntimeAppearanceSearch");var submit=Find<Button>("RuntimeAppearanceTransfer");
                search.Text=first.Id.ToString("D");await Task.Delay(50);
                if(submit.IsEnabled||!Enumerable.Range(0,4).All(i=>Find<CheckBox>("RuntimeAppearanceTake"+i).IsEnabled))
                    throw new Exception("Appearance transfer not explicit");
                Find<CheckBox>("RuntimeAppearanceTake0").IsChecked=true;Find<CheckBox>("RuntimeAppearanceTake2").IsChecked=true;
                search.Text=linked.Id.ToString("D");await Task.Delay(60);
                if(Find<CheckBox>("RuntimeAppearanceTake0").IsEnabled||Find<CheckBox>("RuntimeAppearanceTake1").IsEnabled||
                    !Find<CheckBox>("RuntimeAppearanceTake2").IsEnabled||!Find<CheckBox>("RuntimeAppearanceTake3").IsEnabled)
                    throw new Exception("Material-controlled opacity/color should not be transferable");
                Find<CheckBox>("RuntimeAppearanceTake3").IsChecked=true;
                search.Text="";Find<CheckBox>("RuntimeAppearanceOnlyMarked").IsChecked=true;await Task.Delay(60);
                if(Find<ListBox>("RuntimeAppearanceRows").Items.Count!=2||!submit.IsEnabled||
                    submit.Content?.ToString()!=EditorLocalization.Format("RuntimePoseTransferBatch",2))
                    throw new Exception("Appearance marks lost across search");
                CaptureTestWindow(dialog,"runtime-appearance-transfer");submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expectedA=authoredOther with{OpacityPercent=30,MirrorFlags=3};
            var expectedB=b.Source.Value.Presentation with{MirrorFlags=2};
            if(SceneSpritePresentation.Read(_currentScene!.Entities[0])!=expectedA||
                SceneSpritePresentation.Read(_currentScene.Entities[1])!=expectedB||SceneMaterials.Read(_currentScene.Entities[1])!=material.Id||
                _currentScene.Entities[2]!=other||project.Materials.Single()!=material||!_history.CanUndo||
                !snapshot.SequenceEqual(runtime.CaptureSnapshot()))
                throw new Exception("Appearance transfer changed unselected fields, source material, other entity or runtime");
            MoveHistory(false);
            if(_currentScene!=before||_history.CanUndo||!_history.CanRedo)throw new Exception("Appearance batch must be exactly one undo");
            MoveHistory(true);
            if(SceneSpritePresentation.Read(_currentScene!.Entities[0])!=expectedA||Apply(requestA,requestB)!=RuntimePoseTransferResult.Unchanged)
                throw new Exception("Appearance redo or idempotent transfer");
            if(Apply(requestA with{Fields=RuntimeAppearanceFields.None})!=RuntimePoseTransferResult.Rejected)
                throw new Exception("Empty appearance transfer accepted");
            OnPauseRuntimeClick(null,new RoutedEventArgs());
            if(Apply(requestA,requestB)!=RuntimePoseTransferResult.Rejected)throw new Exception("Appearance transfer must reject resume");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Compare graph-driven appearance and hidden/missing objects in a real paused F5 window without writing authoring.</summary>
    private async Task VerifyRuntimeAppearanceComparisonAsync(DirectoryInfo root)
    {
        ForgeSceneEntity Entity(string name,double x,bool enabled=true)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new(x,0,0,1,1));
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Surface",Tint="#ACCDEF",Opacity=80,Blend=1};
        var changed=SceneMaterials.Assign(new SceneSpritePresentation(100,50,120,4,-3).Write(Entity("Облик",120)),material);
        var hidden=Entity("Скрытый",-120);var still=Entity("Обычный",0);
        var disabled=Entity("Отключённый",240,false);var missing=Entity("Пропал",360);
        var scene=new ForgeSceneManifest{SceneId=Guid.NewGuid(),Name="Appearance",Entities=[changed,hidden,still,disabled]};
        var baseline=RuntimeAppearanceComparison.Baseline([..scene.Entities,missing]);
        var initial=SceneSpritePresentation.Read(changed)!.Value;
        var pure=RuntimeAppearanceComparison.Compare(baseline,[
            new(changed.Id,ForgeSceneTransform2D.Read(changed),null,changed.Name,true,initial,HasMaterial:true),
            new(hidden.Id,ForgeSceneTransform2D.Read(hidden),null,hidden.Name,false),
            new(still.Id,ForgeSceneTransform2D.Read(still),null,still.Name,true,SceneSpritePresentation.Default),
            new(Guid.NewGuid(),ForgeTransform2D.Default,null,"internal")]);
        if(!pure.Select(r=>r.Status).SequenceEqual(new[]{RuntimePoseStatus.Unchanged,RuntimePoseStatus.Changed,
            RuntimePoseStatus.Unchanged,RuntimePoseStatus.Disabled,RuntimePoseStatus.Missing})||pure[3].Live.HasValue||pure[4].Live.HasValue)
            throw new Exception("Appearance comparison UUID/default/visibility classification");
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"RuntimeAppearanceCompare")).FullName;
        var draft=SceneGraphDraft.Create("Appearance graph",[],sceneEntities:ProjectService.GraphEntities(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var opacity=draft.AddNode(GraphNodeTypes.SetOpacity,100,0);draft.SetProperties(opacity,"",changed.Id,40);
        var tint=draft.AddNode(GraphNodeTypes.SetTint,200,0);draft.SetProperties(tint,"",changed.Id,0x123456);
        var mirror=draft.AddNode(GraphNodeTypes.SetMirror,300,0);draft.SetProperties(mirror,"",changed.Id,3);
        draft.Connect(start,"out",opacity);draft.Connect(opacity,"out",tint);draft.Connect(tint,"out",mirror);draft.Connect(mirror,"out",message);
        var graph=GraphCompiler.Compile(draft.Document,sceneEntities:ProjectService.GraphEntities(scene));
        using var runtime=EngineRuntimeService.StartScene(directory,scene.Entities,null,180,SceneMovementKeys.Default,
            graph:graph,materials:[material]);
        var preview=new RuntimePreviewWindow(directory,runtime,SceneCamera.Default);
        preview.EnablePoseComparison(scene);preview.Show();
        try
        {
            await Task.Delay(150);
            var button=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimeAppearanceComparison");
            if(button.IsEnabled||!button.IsVisible)throw new Exception("Appearance comparison available while running");
            runtime.SetPaused(true);preview.SetPlaybackState(true);
            runtime.SetPreviewVisibility(hidden.Id,false);preview.Render(runtime.CaptureSnapshot());await Task.Delay(30);
            var snapshot=runtime.CaptureSnapshot();
            var rows=RuntimeAppearanceComparison.Compare(RuntimeAppearanceComparison.Baseline(scene.Entities),snapshot);
            var expected=initial with{OpacityPercent=40,TintRgb=0x123456,MirrorFlags=3};
            if(rows[0].Status!=RuntimePoseStatus.Changed||rows[0].Live!=new RuntimeAppearanceValue(expected,true,true)||
                rows[1].Status!=RuntimePoseStatus.Changed||rows[1].Live?.Visible!=false||
                rows[2].Status!=RuntimePoseStatus.Unchanged||rows[3].Status!=RuntimePoseStatus.Disabled||
                runtime.InspectLogic()?.Error is not null||!button.IsEnabled)
                throw new Exception("Appearance comparison did not preserve actual live graph fields");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimeAppearanceComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var list=Find<ListBox>("RuntimeAppearanceRows");
                if(list.Items.Count!=2)throw new Exception("Appearance changed-only filter");
                Find<TextBox>("RuntimeAppearanceSearch").Text=changed.Id.ToString("D");await Task.Delay(60);
                var details=Find<Grid>("RuntimeAppearanceDetail");
                string? Cell(int row,int column)=>details.Children.OfType<TextBlock>().Single(c=>Grid.GetRow(c)==row&&Grid.GetColumn(c)==column).Text;
                if(list.Items.Count!=1||Cell(2,1)!="80%"||Cell(2,2)!="40%"||Cell(3,1)!="#ACCDEF"||Cell(3,2)!="#123456"||
                    Cell(4,2)!=EditorLocalization.Get("RuntimeAppearanceYes")||Cell(5,2)!=EditorLocalization.Get("RuntimeAppearanceYes")||
                    Cell(7,2)!="50%"||Cell(9,2)!="4"||Cell(11,2)!=EditorLocalization.Get("RuntimeAppearanceYes"))
                    throw new Exception("Appearance values and linked material are not exact");
                CaptureTestWindow(dialog,"runtime-appearance-comparison");
                Find<TextBox>("RuntimeAppearanceSearch").Text=hidden.Id.ToString("D");await Task.Delay(60);
                if(list.Items.Count!=1||Cell(1,2)!=EditorLocalization.Get("RuntimeAppearanceNo"))
                    throw new Exception("Hidden object must remain searchable");
                Find<CheckBox>("RuntimeAppearanceOnlyChanged").IsChecked=false;
                Find<TextBox>("RuntimeAppearanceSearch").Text=disabled.Id.ToString("D");await Task.Delay(60);
                if(list.Items.Count!=1||Cell(1,2)!="—")throw new Exception("Disabled object must not invent live values");
                Find<Button>("RuntimeAppearanceClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var marker=preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==changed.Id);
            var point=new Point(Canvas.GetLeft(marker)+marker.Width/2,Canvas.GetTop(marker)+marker.Height/2);
            var action=preview.BuildPreviewMenu(point).Items.OfType<MenuItem>().Single(x=>Equals(x.Header,EditorLocalization.Get("RuntimeAppearanceInspectObject")));
            action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(100);
            var context=preview.OwnedWindows.OfType<RuntimeAppearanceComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                if(context.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name=="RuntimeAppearanceSearch").Text!=changed.Id.ToString("D"))
                    throw new Exception("Appearance context selection is not the actual rendered UUID");
            }
            finally{context.Close();}
            if(!runtime.CaptureSnapshot().SequenceEqual(snapshot)||SceneSpritePresentation.Read(changed)!=initial||SceneMaterials.Read(changed)!=material.Id)
                throw new Exception("Read-only appearance comparison altered runtime, source or material");
            preview.SetPlaybackState(false);
            if(button.IsEnabled)throw new Exception("Appearance comparison active after resume");
        }
        finally{preview.Close();runtime.Dispose();}
        using var standalone=EngineRuntimeService.StartScene(directory,scene.Entities,null,180,SceneMovementKeys.Default);
        var unconfigured=new RuntimePreviewWindow(directory,standalone,SceneCamera.Default);
        unconfigured.Show();
        try
        {
            await Task.Delay(80);unconfigured.SetPlaybackState(true);
            if(unconfigured.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimeAppearanceComparison").IsVisible)
                throw new Exception("Appearance comparison leaked into standalone");
        }
        finally{unconfigured.Close();}
    }

    /// <summary>Paused runtime snapshot compares UUID-matched 2D poses, with Float32 equality and explicit unavailable objects.</summary>
    private async Task VerifyRuntimePoseComparisonAsync(DirectoryInfo root)
    {
        ForgeSceneEntity Entity(string name,ForgeTransform2D pose,bool enabled=true)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},pose);
        var moved=Entity("Движение",new(0,0,0,1,1));
        var still=Entity("Статичный",new(.1,.2,0,1,1));
        var disabled=Entity("Отключённый",ForgeTransform2D.Default,false);
        var missing=Entity("Пропал",ForgeTransform2D.Default);
        var invalid=Entity("Вне границ",ForgeTransform2D.Default);
        var baseline=RuntimePoseComparison.Baseline([moved,still,disabled,missing,invalid]);
        var rows=RuntimePoseComparison.Compare(baseline,[
            new(moved.Id,new(8,4,0,1,2),null,moved.Name),
            new(still.Id,new((float).1,(float).2,0,1,1),null,still.Name),
            new(invalid.Id,new(10001,0,0,1,1),null,invalid.Name)]);
        if(!rows.Select(r=>r.Status).SequenceEqual(new[]{RuntimePoseStatus.Changed,RuntimePoseStatus.Unchanged,RuntimePoseStatus.Disabled,
            RuntimePoseStatus.Missing,RuntimePoseStatus.OutOfBounds})||rows[2].Live.HasValue||rows[3].Live.HasValue||
            rows[0].Source.Pose!=ForgeTransform2D.Default)
            throw new Exception("Runtime pose comparison classification");
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"RuntimePoseCompare")).FullName;
        var scene=new ForgeSceneManifest{SceneId=Guid.NewGuid(),Name="Compare",Entities=[moved,still,disabled]};
        using var runtime=EngineRuntimeService.StartScene(directory,scene.Entities,moved,180,SceneMovementKeys.Default);
        var preview=new RuntimePreviewWindow(directory,runtime,SceneCamera.Default);
        preview.EnablePoseComparison(scene);preview.Show();
        try
        {
            await Task.Delay(150);
            var button=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimePoseComparison");
            if(button.IsEnabled||!button.IsVisible)throw new Exception("Runtime pose comparison available while running");
            runtime.SetPaused(true);runtime.SetPreviewFocus(true);runtime.SetMovementKey(3,true);runtime.Step();runtime.SetMovementKey(3,false);
            preview.SetPlaybackState(true);preview.Render(runtime.CaptureSnapshot());
            if(!button.IsEnabled)throw new Exception("Runtime pose comparison unavailable while paused");
            var snapshot=runtime.CaptureSnapshot();
            if(RuntimePoseComparison.Compare(RuntimePoseComparison.Baseline(scene.Entities),snapshot)[0].Status!=RuntimePoseStatus.Changed)
                throw new Exception("Runtime movement did not produce a live difference");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimePoseComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var list=Find<ListBox>("RuntimePoseRows");
                if(list.Items.Count!=1||!list.Items[0]!.ToString()!.Contains(moved.Name))
                    throw new Exception("Runtime changed filter");
                Find<CheckBox>("RuntimePoseOnlyChanged").IsChecked=false;
                await Task.Delay(60);
                if(list.Items.Count!=3)throw new Exception("Runtime all authored objects filter");
                Find<TextBox>("RuntimePoseSearch").Text=disabled.Id.ToString("D");
                await Task.Delay(60);
                if(list.Items.Count!=1||!list.Items[0]!.ToString()!.Contains(disabled.Name)||
                    !Find<TextBlock>("RuntimePoseStatus").Text!.Contains(EditorLocalization.Get("RuntimePoseDisabled")))
                    throw new Exception("Runtime comparison UUID search: "+list.Items.Count+" / "+Find<TextBlock>("RuntimePoseStatus").Text);
                Find<TextBox>("RuntimePoseSearch").Text="";Find<CheckBox>("RuntimePoseOnlyChanged").IsChecked=true;
                await Task.Delay(60);
                CaptureTestWindow(dialog,"runtime-pose-comparison");
                Find<Button>("RuntimePoseClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            if(!runtime.CaptureSnapshot().SequenceEqual(snapshot)||ForgeSceneTransform2D.Read(scene.Entities[0])!=ForgeTransform2D.Default)
                throw new Exception("Read-only comparison altered runtime or authoring");
        }
        finally{preview.Close();runtime.Dispose();}
        using var standaloneRuntime=EngineRuntimeService.StartScene(directory,scene.Entities,moved,180,SceneMovementKeys.Default);
        var noBaseline=new RuntimePreviewWindow(directory,standaloneRuntime,SceneCamera.Default);
        noBaseline.Show();
        try
        {
            await Task.Delay(100);noBaseline.SetPlaybackState(true);
            if(noBaseline.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimePoseComparison").IsVisible)
                throw new Exception("Pose comparison leaked into unconfigured preview");
        }
        finally{noBaseline.Close();}
    }

    /// <summary>Transfer explicitly selected paused runtime fields into the same authored scene, without changing simulation.</summary>
    private async Task VerifyRuntimePoseTransferAsync(DirectoryInfo root)
    {
        var id=Guid.NewGuid();
        var authored=new ForgeTransform2D(0,0,0,1,1);
        var live=new ForgeTransform2D(8,4,0,2,1);
        var request=new RuntimePoseTransfer(id,authored,live,RuntimePoseFields.PositionX);
        var current=authored with{PositionY=17,ScaleX=3};
        if(!RuntimePoseTransferPlan.TryPlan(current,request,out var planned)||planned!=current with{PositionX=8}||
            RuntimePoseTransferPlan.TryPlan(current with{PositionX=3},request,out _)||
            !RuntimePoseTransferPlan.TryPlan(planned,request,out var same)||same!=planned||
            RuntimePoseTransferPlan.TryPlan(current,request with{Fields=RuntimePoseFields.Rotation},out _)||
            RuntimePoseTransferPlan.TryPlan(current,request with{Fields=(RuntimePoseFields)32},out _)||
            RuntimePoseTransferPlan.TryPlan(current,request with{Live=live with{PositionX=10001}},out _))
            throw new Exception("Runtime pose transfer plan protections");
        var project=await _projectService.CreateAsync(root.FullName,"Runtime pose transfer");
        await ShowProjectAsync(project);
        var mover=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=id,Name="Перенос",Enabled=true},authored);
        var other=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Другой",Enabled=true},
            authored with{PositionX=100});
        _currentScene=new ScenePlayer(id,180).Write(_currentScene! with{Entities=[mover,other]});
        ResetHistory();RefreshHierarchy(id);
        var baseline=_currentScene;
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            OnPauseRuntimeClick(null,new RoutedEventArgs());
            var runtime=_runtimeService!;
            runtime.SetPreviewFocus(true);runtime.SetMovementKey(3,true);
            OnStepRuntimeClick(null,new RoutedEventArgs());runtime.SetMovementKey(3,false);
            var snapshot=runtime.CaptureSnapshot();
            var captured=snapshot.Single(e=>e.Id==id).Transform;
            if(!_runtimePaused||captured.PositionX==authored.PositionX)throw new Exception("No paused movement to transfer");
            var preview=_runtimePreview!;
            var button=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="RuntimePoseComparison");
            // Another authored field can change independently after the runtime starts.
            _currentScene=baseline with{Entities=[ForgeSceneTransform2D.Write(mover,authored with{PositionY=17}),other]};
            var before=_currentScene;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimePoseComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var x=Find<CheckBox>("RuntimePoseTake0");
                var transfer=Find<Button>("RuntimePoseTransfer");
                if(!x.IsEnabled||Find<CheckBox>("RuntimePoseTake1").IsEnabled||transfer.IsEnabled)
                    throw new Exception("Transfer must be explicit and limited to changed fields");
                x.IsChecked=true;
                if(!transfer.IsEnabled)throw new Exception("Transfer field selection");
                CaptureTestWindow(dialog,"runtime-pose-transfer");
                transfer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expected=authored with{PositionX=captured.PositionX,PositionY=17};
            if(ForgeSceneTransform2D.Read(_currentScene!.Entities[0])!=expected||_currentScene.Entities[1]!=other||
                !_history.CanUndo||!snapshot.SequenceEqual(runtime.CaptureSnapshot()))
                throw new Exception("Transfer did not preserve unrelated authored fields and live world");
            MoveHistory(false);
            if(_currentScene!=before||_history.CanUndo||!_history.CanRedo)throw new Exception("Transfer undo was not atomic");
            MoveHistory(true);
            if(ForgeSceneTransform2D.Read(_currentScene!.Entities[0])!=expected)throw new Exception("Transfer redo");
            var take=new RuntimePoseTransfer(id,authored,captured,RuntimePoseFields.PositionX);
            var edited=_currentScene;
            if(ApplyCapturedRuntimePose(project,baseline,runtime,take)!=RuntimePoseTransferResult.Unchanged||
                ApplyCapturedRuntimePose(project,baseline,runtime,take with{Live=captured with{PositionX=captured.PositionX+1}})!=RuntimePoseTransferResult.Rejected)
                throw new Exception("Repeat or stale snapshot transfer result");
            _fixedObjects.Add(id);
            if(ApplyCapturedRuntimePose(project,baseline,runtime,take)!=RuntimePoseTransferResult.Rejected||_currentScene!=edited)
                throw new Exception("Locked transfer was not rejected");
            _fixedObjects.Remove(id);
            MoveHistory(false);
            if(_currentScene!=before||_history.CanUndo)throw new Exception("Rejected/no-op transfer added history");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Marks belong to each UUID across filters and transfer together, or not at all on any conflict.</summary>
    private async Task VerifyRuntimePoseBatchAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Runtime pose batch");
        await ShowProjectAsync(project);
        var mover=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Движение",Enabled=true},
            ForgeTransform2D.Default);
        var decoration=new SceneDecorBehaviour("rotate",90,0).Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Вращение",Enabled=true},new(100,50,0,1,1)));
        var untouched=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Статичный",Enabled=true},new(200,40,0,2,1));
        _currentScene=new ScenePlayer(mover.Id,180).Write(_currentScene! with{Entities=[mover,decoration,untouched]});
        ResetHistory();RefreshHierarchy(mover.Id);
        var baseline=_currentScene;
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            OnPauseRuntimeClick(null,new RoutedEventArgs());
            var runtime=_runtimeService!;
            runtime.SetPreviewFocus(true);runtime.SetMovementKey(3,true);OnStepRuntimeClick(null,new RoutedEventArgs());runtime.SetMovementKey(3,false);
            var snapshot=runtime.CaptureSnapshot();
            var a=snapshot.Single(e=>e.Id==mover.Id).Transform;
            var b=snapshot.Single(e=>e.Id==decoration.Id).Transform;
            var fromA=ForgeSceneTransform2D.Read(mover);var fromB=ForgeSceneTransform2D.Read(decoration);
            if(a.PositionX==fromA.PositionX||b.RotationDegrees==fromB.RotationDegrees)throw new Exception("Batch needs two independently changed live objects");
            var requests=new[]{new RuntimePoseTransfer(mover.Id,fromA,a,RuntimePoseFields.PositionX),
                new RuntimePoseTransfer(decoration.Id,fromB,b,RuntimePoseFields.Rotation)};
            _fixedObjects.Add(decoration.Id);
            if(ApplyCapturedRuntimePoses(project,baseline,runtime,requests)!=RuntimePoseTransferResult.Rejected||_currentScene!=baseline||_history.CanUndo)
                throw new Exception("A locked member must reject the entire batch");
            _fixedObjects.Remove(decoration.Id);
            if(ApplyCapturedRuntimePoses(project,baseline,runtime,[requests[0],requests[1] with{Live=b with{RotationDegrees=b.RotationDegrees+1}}])!=RuntimePoseTransferResult.Rejected||
                ApplyCapturedRuntimePoses(project,baseline,runtime,[requests[0],requests[0]])!=RuntimePoseTransferResult.Rejected||
                ApplyCapturedRuntimePoses(project,baseline,runtime,Enumerable.Repeat(requests[0],65).ToArray())!=RuntimePoseTransferResult.Rejected||
                _currentScene!=baseline||_history.CanUndo)throw new Exception("Batch stale/duplicate/limit guards");
            var preview=_runtimePreview!;
            preview.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="RuntimePoseComparison").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimePoseComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var search=Find<TextBox>("RuntimePoseSearch");
                var list=Find<ListBox>("RuntimePoseRows");
                var onlyMarked=Find<CheckBox>("RuntimePoseOnlyMarked");
                var transfer=Find<Button>("RuntimePoseTransfer");
                async Task Choose(Guid id){search.Text=id.ToString("D");await Task.Delay(60);}
                await Choose(mover.Id);
                Find<CheckBox>("RuntimePoseTake0").IsChecked=true;
                await Choose(decoration.Id);
                Find<CheckBox>("RuntimePoseTake2").IsChecked=true;
                await Choose(mover.Id);
                if(Find<CheckBox>("RuntimePoseTake0").IsChecked!=true||!transfer.IsEnabled||_currentScene!=baseline)
                    throw new Exception("Marks were not retained or changed authoring prematurely");
                search.Text="";onlyMarked.IsChecked=true;await Task.Delay(80);
                if(list.Items.Count!=2)throw new Exception("Marked-only list must include both selected objects");
                Find<Button>("RuntimePoseClearMarks").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(60);
                if(transfer.IsEnabled||onlyMarked.IsChecked==true)throw new Exception("Clear marks did not clear the batch");
                await Choose(mover.Id);Find<CheckBox>("RuntimePoseTake0").IsChecked=true;
                await Choose(decoration.Id);Find<CheckBox>("RuntimePoseTake2").IsChecked=true;
                // The marked-only filter is reviewable; hidden marks still appear in the explicit batch count.
                search.Text="";onlyMarked.IsChecked=true;await Task.Delay(80);
                if(list.Items.Count!=2||!Equals(transfer.Content,EditorLocalization.Format("RuntimePoseTransferBatch",2)))
                    throw new Exception("Batch count or marked review");
                CaptureTestWindow(dialog,"runtime-pose-batch");
                transfer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expectedA=fromA with{PositionX=a.PositionX};var expectedB=fromB with{RotationDegrees=b.RotationDegrees};
            if(ForgeSceneTransform2D.Read(_currentScene!.Entities[0])!=expectedA||
                ForgeSceneTransform2D.Read(_currentScene.Entities[1])!=expectedB||_currentScene.Entities[2]!=untouched||
                !_history.CanUndo||!snapshot.SequenceEqual(runtime.CaptureSnapshot()))throw new Exception("Batch changed unrelated fields/live world or failed transfer");
            if(ApplyCapturedRuntimePoses(project,baseline,runtime,requests)!=RuntimePoseTransferResult.Unchanged)
                throw new Exception("Batch repeat should be a no-op");
            MoveHistory(false);
            if(_currentScene!=baseline||_history.CanUndo||!_history.CanRedo)throw new Exception("Batch must have exactly one undo");
            MoveHistory(true);
            if(ForgeSceneTransform2D.Read(_currentScene!.Entities[0])!=expectedA||
                ForgeSceneTransform2D.Read(_currentScene.Entities[1])!=expectedB)throw new Exception("Batch redo");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Right-click comparison follows actual rendered layer order, rotation and visibility, including unchanged objects.</summary>
    private async Task VerifyRuntimePosePickAsync(DirectoryInfo root)
    {
        ForgeSceneEntity Entity(string name,int layer,int opacity,double rotation)=>new SceneSpritePresentation(opacity,100,100,layer).Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new(0,0,rotation,1,1)));
        var top=Entity("Верхний",10,100,90);
        var bottom=Entity("Нижний",-10,100,0);
        var transparent=Entity("Прозрачный",20,0,0);
        var scene=new ForgeSceneManifest{SceneId=Guid.NewGuid(),Name="Pick",Entities=[top,bottom,transparent]};
        string directory=Directory.CreateDirectory(Path.Combine(root.FullName,"RuntimePosePick")).FullName;
        using var runtime=EngineRuntimeService.StartScene(directory,scene.Entities,null,180,SceneMovementKeys.Default);
        var preview=new RuntimePreviewWindow(directory,runtime,SceneCamera.Default);
        preview.EnablePoseComparison(scene);preview.Show();
        try
        {
            await Task.Delay(150);preview.Render(runtime.CaptureSnapshot());await Task.Delay(50);
            var marker=preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==top.Id);
            var center=new Point(Canvas.GetLeft(marker)+marker.Width/2,Canvas.GetTop(marker)+marker.Height/2);
            if(preview.PickRenderedEntity(center)?.Id!=top.Id||
                preview.PickRenderedEntity(center+new Vector(marker.Width*.4,0))?.Id!=bottom.Id||
                preview.PickRenderedEntity(center+new Vector(0,marker.Width*.4))?.Id!=top.Id||
                preview.PickRenderedEntity(new Point(-1,-1)) is not null)
                throw new Exception("Rendered pick must respect rotation, actual layering, transparent objects and clipping");
            string label=EditorLocalization.Get("RuntimePoseInspectObject");
            MenuItem? Inspect(ContextMenu menu)=>menu.Items.OfType<MenuItem>().SingleOrDefault(x=>Equals(x.Header,label));
            if(Inspect(preview.BuildPreviewMenu(center)) is not null)throw new Exception("Pick comparison visible while running");
            runtime.SetPaused(true);preview.SetPlaybackState(true);
            runtime.SetPreviewVisibility(top.Id,false);preview.Render(runtime.CaptureSnapshot());
            if(preview.PickRenderedEntity(center)?.Id!=bottom.Id)throw new Exception("Hidden object still picked");
            runtime.RevealPreviewObjects();preview.Render(runtime.CaptureSnapshot());
            var before=runtime.CaptureSnapshot();
            var action=Inspect(preview.BuildPreviewMenu(center))??throw new Exception("Paused object comparison missing");
            action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<RuntimePoseComparisonWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var list=Find<ListBox>("RuntimePoseRows");
                if(Find<TextBox>("RuntimePoseSearch").Text!=top.Id.ToString("D")||
                    Find<CheckBox>("RuntimePoseOnlyChanged").IsChecked==true||
                    list.Items.Count!=1||!list.Items[0]!.ToString()!.Contains(top.Name))
                    throw new Exception("Picked object not opened by stable UUID");
                Find<TextBox>("RuntimePoseSearch").Text="";await Task.Delay(60);
                if(list.Items.Count!=3)throw new Exception("Picked comparison could not return to entire scene");
                CaptureTestWindow(dialog,"runtime-pose-pick");
                Find<Button>("RuntimePoseClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            if(!before.SequenceEqual(runtime.CaptureSnapshot()))throw new Exception("Pick comparison mutated live state");
        }
        finally{preview.Close();}
    }

    /// <summary>Run an actual paused native trial with independent undo/redo, owner guards and explicit authored transfer.</summary>
    private async Task VerifyRuntimePoseTrialAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Runtime pose trial");
        await ShowProjectAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity
            {Id=Guid.NewGuid(),Name=name,Enabled=true},new(x,0,0,1,1));
        var player=Entity("Игрок",0);var free=Entity("Декор",90);
        var rotating=new SceneDecorBehaviour("rotate",90,0).Write(Entity("Вращение",180));
        var collider=SceneBox2D.Write(Entity("Стена",270),new SceneBox2D(40,40));
        var invisible=new SceneSpritePresentation(0,100,100).Write(Entity("Прозрачный",360));
        _currentScene=new ScenePlayer(player.Id,180).Write(_currentScene! with{Entities=[player,free,rotating,collider,invisible]});
        ResetHistory();RefreshHierarchy(free.Id);
        var baseline=_currentScene;
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            var runtime=_runtimeService!;var preview=_runtimePreview!;var prior=ForgeSceneTransform2D.Read(free);
            if(runtime.CanEditPreviewTrialPose(free.Id)||runtime.TryApplyPreviewTrialPose(free.Id,prior,prior with{PositionX=100}))
                throw new Exception("Trial allowed while running");
            OnPauseRuntimeClick(null,new RoutedEventArgs());await Task.Delay(150);preview.Render(runtime.CaptureSnapshot());
            if(!runtime.CanEditPreviewTrialPose(free.Id)||runtime.CanEditPreviewTrialPose(player.Id)||
                runtime.CanEditPreviewTrialPose(rotating.Id)||runtime.CanEditPreviewTrialPose(collider.Id)||runtime.CanEditPreviewTrialPose(invisible.Id)||
                runtime.TryApplyPreviewTrialPose(free.Id,prior with{PositionX=1},prior with{PositionX=100})||
                runtime.TryApplyPreviewTrialPose(free.Id,prior,prior with{ScaleX=double.Epsilon}))
                throw new Exception("Trial ownership and stale/Float32 guards");
            Point Center(Guid id)
            {
                var marker=preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==id);
                return new(Canvas.GetLeft(marker)+marker.Width/2,Canvas.GetTop(marker)+marker.Height/2);
            }
            MenuItem Action(string key,Point point)=>preview.BuildPreviewMenu(point).Items.OfType<MenuItem>()
                .Single(c=>Equals(c.Header,EditorLocalization.Get(key)));
            void Click(MenuItem item)=>item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            ForgeTransform2D Live()=>runtime.CaptureSnapshot().Single(e=>e.Id==free.Id).Transform;
            _fixedObjects.Add(free.Id);
            if(Action("RuntimePoseTrialTitle",Center(free.Id)).IsEnabled)throw new Exception("Editor lock must disable trial");
            _fixedObjects.Remove(free.Id);
            Click(Action("RuntimePoseTrialTitle",Center(free.Id)));await Task.Delay(100);
            var canceled=preview.OwnedWindows.OfType<GroupTransformWindow>().Single(w=>w.IsVisible);
            canceled.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="GroupTransformCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if(Live()!=prior||runtime.PreviewTrialPoseHistoryTarget(false)!=null)throw new Exception("Cancel changed trial state");
            Click(Action("RuntimePoseTrialTitle",Center(free.Id)));await Task.Delay(100);
            var dialog=preview.OwnedWindows.OfType<GroupTransformWindow>().Single(w=>w.IsVisible);
            try
            {
                T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var input=Find<TextBox>("GroupTransformPositionX");
                var apply=Find<Button>("GroupTransformApply");
                if(apply.IsEnabled)throw new Exception("Empty trial draft can apply");
                input.Text="1/0";await Task.Delay(60);apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!dialog.IsVisible||string.IsNullOrEmpty(Find<TextBlock>("GroupTransformError").Text)||Live()!=prior)
                    throw new Exception("Invalid trial draft wrote pose or closed");
                input.Text="+=32";Find<TextBox>("GroupTransformRotation").Text="45";Find<TextBox>("GroupTransformScaleX").Text="1,5";
                await Task.Delay(60);CaptureTestWindow(dialog,"runtime-pose-trial");
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            }
            finally{if(dialog.IsVisible)dialog.Close();}
            var expected=prior with{PositionX=122,RotationDegrees=45,ScaleX=1.5};
            if(Live()!=expected||_currentScene!=baseline||_history.CanUndo||runtime.PreviewTrialPoseHistoryTarget(false)!=free.Id)
                throw new Exception("Trial did not update only native pose");
            Click(Action("RuntimePoseTrialUndo",Center(free.Id)));
            if(Live()!=prior||runtime.PreviewTrialPoseHistoryTarget(true)!=free.Id||_currentScene!=baseline)throw new Exception("Trial undo");
            Click(Action("RuntimePoseTrialRedo",Center(free.Id)));
            if(Live()!=expected||_currentScene!=baseline)throw new Exception("Trial redo");
            var transfer=new RuntimePoseTransfer(free.Id,prior,expected,RuntimePoseFields.PositionX|RuntimePoseFields.Rotation|RuntimePoseFields.ScaleX);
            if(ApplyCapturedRuntimePoses(project,baseline,runtime,[transfer])!=RuntimePoseTransferResult.Applied||
                !_history.CanUndo||ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e=>e.Id==free.Id))!=expected||Live()!=expected)
                throw new Exception("Explicit transfer from trial to authoring");
            MoveHistory(false);
            if(_currentScene!=baseline||Live()!=expected)throw new Exception("Authored undo must not change live trial");
            OnStepRuntimeClick(null,new RoutedEventArgs());
            if(runtime.PreviewTrialPoseHistoryTarget(false)!=null||runtime.PreviewTrialPoseHistoryTarget(true)!=null||Live()!=expected)
                throw new Exception("Step did not invalidate pose-only history");
            // A new trial history is bounded and cleared on resume, without treating simulation as rewindable.
            for(int i=0;i<35;i++)
            {
                var old=Live();
                if(!runtime.TryApplyPreviewTrialPose(free.Id,old,old with{PositionX=old.PositionX+1}))
                    throw new Exception("Trial history recording");
            }
            for(int i=0;i<32;i++)if(!runtime.TryMovePreviewTrialPose(false))throw new Exception("Trial history bounded undo");
            if(runtime.PreviewTrialPoseHistoryTarget(false)!=null||Live().PositionX!=expected.PositionX+3)
                throw new Exception("Trial history kept more than 32 entries");
            for(int i=0;i<32;i++)if(!runtime.TryMovePreviewTrialPose(true))throw new Exception("Trial history bounded redo");
            OnPauseRuntimeClick(null,new RoutedEventArgs());OnPauseRuntimeClick(null,new RoutedEventArgs());
            if(runtime.PreviewTrialPoseHistoryTarget(false)!=null||runtime.PreviewTrialPoseHistoryTarget(true)!=null||Live().PositionX!=expected.PositionX+35)
                throw new Exception("Resume did not invalidate pose-only history");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Drag a paused rendered marker as a visual draft, then apply one native trial at release.</summary>
    private async Task VerifyRuntimePoseDragAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Runtime pose drag");
        await ShowProjectAsync(project);
        var actor=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player",Enabled=true},
            ForgeTransform2D.Default);
        var free=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Drag",Enabled=true},
            new(80,0,15,1,1));
        _currentScene=new SceneCamera(actor.Id,2).Write(new ScenePlayer(actor.Id,180).Write(_currentScene! with{Entities=[actor,free]}));
        ResetHistory();RefreshHierarchy(free.Id);
        var baseline=_currentScene;
        try
        {
            StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,baseline.Entities,false,runtimeScene:baseline);
            var runtime=_runtimeService!;var preview=_runtimePreview!;
            var toggle=preview.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
                .Single(c=>c.Name=="RuntimePoseTrialDrag");
            if(toggle.IsEnabled)throw new Exception("Mouse trial available during running simulation");
            OnPauseRuntimeClick(null,new RoutedEventArgs());await Task.Delay(150);preview.Render(runtime.CaptureSnapshot());
            Border Marker(Guid id)=>preview.GetVisualDescendants().OfType<Border>().Single(c=>c.Tag is Guid tag&&tag==id);
            Point Center(Guid id){var m=Marker(id);return new(Canvas.GetLeft(m)+m.Width/2,Canvas.GetTop(m)+m.Height/2);}
            ForgeTransform2D Live()=>runtime.CaptureSnapshot().Single(e=>e.Id==free.Id).Transform;
            var prior=Live();var marker=Marker(free.Id);var origin=Center(free.Id);
            var delta=new Vector(40,-20);double left=Canvas.GetLeft(marker),top=Canvas.GetTop(marker);
            if(marker.Width!=128)throw new Exception("Drag test expected a 2x zoomed marker");
            if(!toggle.IsEnabled||toggle.IsChecked==true||preview.TryBeginTrialDrag(origin))
                throw new Exception("Trial drag must be explicitly enabled");
            toggle.IsChecked=true;
            if(!preview.TryBeginTrialDrag(origin)||!preview.FinishTrialDrag(origin)||runtime.PreviewTrialPoseHistoryTarget(false)!=null)
                throw new Exception("Click without movement created trial history");
            if(preview.TryBeginTrialDrag(Center(actor.Id))||!preview.TryBeginTrialDrag(origin))
                throw new Exception("Trial drag ownership");
            preview.UpdateTrialDrag(origin+delta);
            if(Live()!=prior||Canvas.GetLeft(marker)!=left+40||Canvas.GetTop(marker)!=top-20||_currentScene!=baseline)
                throw new Exception("Drag must be visual draft only");
            if(!preview.CancelTrialDrag()||Canvas.GetLeft(marker)!=left||Canvas.GetTop(marker)!=top||Live()!=prior||
                runtime.PreviewTrialPoseHistoryTarget(false)!=null)throw new Exception("Drag cancellation changed state");
            if(!preview.TryBeginTrialDrag(origin))throw new Exception("Trial drag restart");
            preview.UpdateTrialDrag(origin+delta);_fixedObjects.Add(free.Id);
            if(preview.FinishTrialDrag(origin+delta)||Live()!=prior||Canvas.GetLeft(marker)!=left)
                throw new Exception("Locked during drag committed");
            _fixedObjects.Remove(free.Id);
            if(!preview.TryBeginTrialDrag(origin)||!preview.FinishTrialDrag(origin+delta))
                throw new Exception("Trial drag release failed");
            var expected=prior with{PositionX=100,PositionY=-10};
            if(Live()!=expected||_currentScene!=baseline||_history.CanUndo||runtime.PreviewTrialPoseHistoryTarget(false)!=free.Id)
                throw new Exception("Drag did not respect zoom or wrote authoring");
            if(!runtime.TryMovePreviewTrialPose(false)||Live()!=prior||runtime.PreviewTrialPoseHistoryTarget(false)!=null)
                throw new Exception("A complete drag must be exactly one live undo");
            preview.Render(runtime.CaptureSnapshot());
            if(!preview.TryBeginTrialDrag(Center(free.Id)))throw new Exception("Trial drag before step");
            preview.UpdateTrialDrag(Center(free.Id)+delta);
            OnStepRuntimeClick(null,new RoutedEventArgs());
            if(preview.FinishTrialDrag(origin+delta)||Live()!=prior)throw new Exception("Step did not cancel visual drag");
            if(!preview.TryBeginTrialDrag(Center(free.Id)))throw new Exception("Trial drag before mode exit");
            toggle.IsChecked=false;
            if(preview.FinishTrialDrag(origin+delta)||Live()!=prior)throw new Exception("Mode exit did not cancel visual drag");
            toggle.IsChecked=true;OnPauseRuntimeClick(null,new RoutedEventArgs());
            if(toggle.IsEnabled||toggle.IsChecked==true||preview.TryBeginTrialDrag(origin)||Live()!=prior)
                throw new Exception("Resume did not end drag mode");
        }
        finally{_fixedObjects.Clear();StopRuntime();}
    }

    /// <summary>Exercises the actual HUD editor dialog and persisted HUD data without publishing source changes.</summary>
    private async Task VerifyHudEditorAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "HUD editor smoke");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var previous = SceneHud.Read(scene);
        var projectDirectory = Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Assets", "Sprites"));
        const string imageAsset = "Assets/Sprites/hud.png";
        File.WriteAllBytes(Path.Combine(projectDirectory, imageAsset), Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFUlEQVR4nGP8////fwYGBgYmBigAAD34BADaOyqcAAAAAElFTkSuQmCC"));
        var tester = GenreHud.Create("Tester");
        var diagnostics = HudLayout.Arrange(tester, 960, 540);
        if (diagnostics.Length != 12 || diagnostics.Any(d => d.X != 16) ||
            !diagnostics.Select(d => d.Y).Order().SequenceEqual(new double[] { 16, 48, 80, 112, 144, 300, 332, 364, 396, 428, 460, 492 }) ||
            !HudLayout.DisplayText(tester.Texts[1], 167).EndsWith("16.7", StringComparison.Ordinal))
            throw new Exception("Tester HUD anchors or frame time");
        foreach (var genreName in GenreHud.Names)
        {
            var genre = GenreHud.Create(genreName);
            var pair = GenreHud.Append(genre, GenreHud.Create(genreName));
            if (pair.Meters.Length != genre.Meters.Length * 2 || pair.Texts.Length != genre.Texts.Length * 2 ||
                pair.Buttons.Length != genre.Buttons.Length * 2 || !pair.Buttons.Take(genre.Buttons.Length).SequenceEqual(genre.Buttons))
                throw new Exception("HUD template identity or element loss");
        }
        var dialog = new HudEditorWindow(previous, projectDirectory: projectDirectory);
        var opened = dialog.ShowDialog<HudDocument?>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            Find("HudAdd").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == EditorLocalization.Get("HudDefaultText")))
                throw new Exception("HUD preview text");
            var bindingPicker = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c =>
                c.ItemsSource?.Cast<object>().Any(item => item.ToString() == EditorLocalization.Get("HudHealthBinding")) == true);
            bindingPicker.SelectedIndex = 1;
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == EditorLocalization.Get("HudDefaultText") + "100"))
                throw new Exception("HUD binding editor preview");
            bindingPicker.SelectedIndex = Array.FindIndex(bindingPicker.ItemsSource!.Cast<object>().ToArray(),
                item => item.ToString() == EditorLocalization.Get("HudSessionBinding"));
            var keyInput = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.MaxLength == GraphSessionState.MaxKeyLength);
            if (!keyInput.IsEnabled) throw new Exception("HUD session key editor disabled");
            keyInput.Text = "ОбщийСчёт";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == EditorLocalization.Get("HudDefaultText") + "0"))
                throw new Exception("HUD session binding preview");
            bindingPicker.SelectedIndex = Array.FindIndex(bindingPicker.ItemsSource!.Cast<object>().ToArray(),
                item => item.ToString() == EditorLocalization.Get("GenreSystemCpu"));
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == EditorLocalization.Get("HudDefaultText") + "32"))
                throw new Exception("HUD system CPU binding preview");
            bindingPicker.SelectedIndex = Array.FindIndex(bindingPicker.ItemsSource!.Cast<object>().ToArray(),
                item => item.ToString() == EditorLocalization.Get("GenreNvidiaGpu"));
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == EditorLocalization.Get("HudDefaultText") + "45"))
                throw new Exception("HUD optional GPU binding preview");
            bindingPicker.SelectedIndex = Array.FindIndex(bindingPicker.ItemsSource!.Cast<object>().ToArray(),
                item => item.ToString() == EditorLocalization.Get("GenreViewTime"));
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == EditorLocalization.Get("HudDefaultText") + "5.2"))
                throw new Exception("HUD preparation timing binding preview");
            bindingPicker.SelectedIndex = 0;
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find("HudAddButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if (!dialog.GetVisualDescendants().OfType<Button>().Any(b => b.Tag is Guid && b.Content?.ToString() == EditorLocalization.Get("HudDefaultButton")))
                throw new Exception("HUD button preview");
            Find("HudAddMeter").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if (!dialog.GetVisualDescendants().OfType<ProgressBar>().Any(b => b.Tag is Guid && b.Value == 1))
                throw new Exception("HUD meter preview");
            Find("HudAddImage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if (!dialog.GetVisualDescendants().OfType<Image>().Any(image => image.Tag is Guid && image.Source is not null))
                throw new Exception("HUD image preview");
            Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (await Task.WhenAny(opened, Task.Delay(5000)) != opened) throw new Exception("HUD dialog timeout");
            var document = await opened ?? throw new Exception("HUD dialog save");
            if (previous.Texts.Length != 0 || document.Texts.Length != 1 || previous.Buttons.Length != 0 || document.Buttons.Length != 1 || previous.Meters.Length != 0 || document.Meters.Length != 1 || previous.Images.Length != 0 || document.Images.Length != 1) throw new Exception("HUD dialog isolation");
            scene = SceneHud.Write(scene, document);
            await _projectService.SaveSceneAsync(project, scene);
            var reloaded = await _projectService.LoadMainSceneAsync(project);
            if (!SceneHud.Read(reloaded).Texts.SequenceEqual(document.Texts) || !SceneHud.Read(reloaded).Buttons.SequenceEqual(document.Buttons) || !SceneHud.Read(reloaded).Meters.SequenceEqual(document.Meters) || !SceneHud.Read(reloaded).Images.SequenceEqual(document.Images)) throw new Exception("HUD persistence");
            var buttonId = document.Buttons[0].Id;
            var draft = SceneGraphDraft.Create("HUD graph", [], sceneButtons: new HashSet<Guid> { buttonId },
                hudElements: new HashSet<Guid> { buttonId, document.Texts[0].Id });
            var click = draft.AddNode(GraphNodeTypes.UiClick, 30, 200);
            var count = draft.AddVariable("Clicks", 0);
            var add = draft.AddNode(GraphNodeTypes.AddInt, 200, 200);
            draft.SetProperties(add, "", count, 1);
            draft.Connect(click, "out", add);
            var storeClicks = draft.AddNode(GraphNodeTypes.StoreSessionInt, 460, 200);
            draft.SetProperties(storeClicks, "Клики", count, 0);
            draft.Connect(add, "out", storeClicks);
            draft.Connect(storeClicks, "out", draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id);
            void VisibilityEvent(string key, bool visible, double y)
            {
                var entry = draft.AddNode(GraphNodeTypes.KeyDown, 30, y);
                draft.SetProperties(entry, key, null, 0);
                var toggle = draft.AddNode(GraphNodeTypes.SetHudVisible, 270, y);
                var toggleText = draft.AddNode(GraphNodeTypes.SetHudVisible, 530, y);
                draft.SetProperties(toggle, "", buttonId, 0, visible: visible);
                draft.SetProperties(toggleText, "", document.Texts[0].Id, 0, visible: visible);
                draft.Connect(entry, "out", toggle); draft.Connect(toggle, "out", toggleText);
                draft.Connect(toggleText, "out", draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id);
            }
            VisibilityEvent("H", false, 400); VisibilityEvent("S", true, 600);
            var graph = await ProjectService.SaveSceneGraphAsync(project, reloaded, draft.Document, null);
            var boundLabel = document.Texts[0] with { Id = Guid.NewGuid(), Text = "Клики: ", OffsetY = 100,
                Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = count } };
            var countMeter = document.Meters[0] with { Id = Guid.NewGuid(), Text = "Клики: ", OffsetY = 80,
                Minimum = 0, Maximum = 4, Binding = new HudBinding { Source = HudValueSource.SessionInt, SessionKey = "Клики" } };
            document = document with { Texts = document.Texts.Append(boundLabel).ToArray(), Meters = document.Meters.Append(countMeter).ToArray() };
            // Reject invalid variable references before graph load/export, then save the valid binding.
            var bad = SceneHud.Write(reloaded, document with { Texts = [boundLabel with
                { Binding = boundLabel.Binding! with { VariableId = Guid.NewGuid() } }] });
            try { await ProjectService.LoadSceneGraphAsync(project, bad); throw new Exception("Unknown HUD binding accepted"); }
            catch (InvalidDataException) { }
            reloaded = SceneHud.Write(reloaded, document);
            await _projectService.SaveSceneAsync(project, reloaded);
            reloaded = await _projectService.LoadMainSceneAsync(project);
            var deleted = draft.Document with { Variables = [] };
            try { await ProjectService.SaveSceneGraphAsync(project, reloaded, deleted, graph.Digest); throw new Exception("Deleted bound variable accepted"); }
            catch (InvalidDataException) { }
            var copy = await _projectService.DuplicateSceneAsync(project, "Main.forgeScene", "HUD copy");
            if (!SceneHud.Read(copy).Texts.SequenceEqual(document.Texts) || !SceneHud.Read(copy).Buttons.SequenceEqual(document.Buttons) || !SceneHud.Read(copy).Meters.SequenceEqual(document.Meters) || !SceneHud.Read(copy).Images.SequenceEqual(document.Images)) throw new Exception("HUD scene copy");
            if ((await ProjectService.LoadSceneGraphAsync(project, copy))?.Compiled.HasUiBindings != true)
                throw new Exception("HUD button copied graph reference");
            using var runtime = EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,
                reloaded.Entities, null, 1, SceneMovementKeys.Default, graph: graph.Compiled, hud: SceneHud.Read(reloaded));
            var preview = new RuntimePreviewWindow(Path.GetDirectoryName(project.ProjectFilePath)!, runtime, SceneCamera.Read(reloaded));
            preview.Show();
            try
            {
                await Task.Delay(150);
                preview.Render(runtime.CaptureSnapshot());
                if (!preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == document.Texts[0].Text))
                    throw new Exception("HUD in F5 preview");
                if (!preview.GetVisualDescendants().OfType<Image>().Any(image => image.Tag is Guid id && id == document.Images[0].Id && image.Source is not null))
                    throw new Exception("HUD image in F5 preview");
                var button = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid id && id == buttonId);
                runtime.SetPaused(true); runtime.SetPreviewFocus(true);
                int Count() => runtime.InspectLogic()!.Variables.Single(v => v.Id == count).Value;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (Count() != 0) throw new Exception("HUD button bypassed fixed tick");
                runtime.Step();
                if (Count() != 1 || runtime.InspectLogic()?.EventType != "GraphUiClick")
                    throw new Exception("HUD button F6 graph dispatch");
                preview.Render(runtime.CaptureSnapshot());
                var boundBar = preview.GetVisualDescendants().OfType<ProgressBar>().Single(b => b.Tag is Guid id && id == countMeter.Id);
                if (boundBar.Value != 0.25 || !preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Клики: 1"))
                    throw new Exception("HUD graph and session variable bindings not refreshed");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                runtime.SetPreviewFocus(false); runtime.Step();
                if (Count() != 1) throw new Exception("HUD button focus queue not discarded");
                runtime.SetPreviewFocus(true);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                runtime.Step();
                if (Count() != 3) throw new Exception("HUD button activations lost");
                preview.Render(runtime.CaptureSnapshot());
                if (boundBar.Value != 0.75 || !preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Клики: 3") ||
                    !ReferenceEquals(button, preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid id && id == buttonId)))
                    throw new Exception("HUD bound value rebuilt controls");
                runtime.SetGraphKey("H", true); runtime.Step(); runtime.SetGraphKey("H", false);
                preview.Render(runtime.CaptureSnapshot());
                if (button.IsVisible || runtime.QueueHudClick(buttonId) || runtime.IsHudVisible(document.Texts[0].Id))
                    throw new Exception("Hidden HUD button remained active");
                runtime.SetGraphKey("S", true); runtime.Step(); runtime.SetGraphKey("S", false);
                preview.Render(runtime.CaptureSnapshot());
                if (!button.IsVisible || !runtime.IsHudVisible(document.Texts[0].Id) || Count() != 3)
                    throw new Exception("HUD visibility did not restore existing elements");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); runtime.Step();
                if (Count() != 4) throw new Exception("Shown HUD button did not reactivate");
                // Opening the debugger changes viewport height; test it only after the stable-layout control assertions.
                preview.Render(runtime.CaptureSnapshot());
                var debugButton = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get("GraphDebugShow"));
                debugButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                // ScrollViewer materializes its newly visible content during the next layout pass.
                await Task.Delay(150);
                if (!preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text?.Contains(EditorLocalization.Get("GraphSessionVariables")) == true &&
                    t.Text?.Contains("Клики = 4") == true)) throw new Exception("Session debugger not updated");
                debugButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { preview.Close(); }
        }
        finally { if (dialog.IsVisible) dialog.Close(null); }
    }

    /// <summary>Trusted behaviour bridge checks real ABI identity, transform and fixed/frame phases.</summary>
    private sealed class NativeBehaviourProbe : ProjectForge.GameSdk.GameBehaviour
    {
        internal int Fixed, Frames, Starts;
        internal bool Created, Destroyed, LiveDuringDestroy;
        internal ProjectForge.GameSdk.Transform2D Pose;
        internal ProjectForge.GameSdk.IWorld WorldAccess => World;
        protected override void OnCreate()
        {
            Created = Entity.IsValid;
            Pose = Entity.Get<ProjectForge.GameSdk.Transform2D>();
        }
        protected override void OnStart() => Starts++;
        protected override void OnFixedUpdate(float seconds) => Fixed++;
        protected override void OnUpdate(float seconds) => Frames++;
        protected override void OnDestroy() { Destroyed = true; LiveDuringDestroy = Entity.IsValid; }
    }

    private static void VerifyNativeBehaviours(string directory, ForgeSceneEntity actor)
    {
        var decor = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "SDK decor", Enabled = true },
            new ForgeTransform2D(12, -7, 0, 1, 1));
        var collider = SceneBox2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "SDK collider", Enabled = true }, new SceneBox2D(10, 10));
        using var session = new EngineRuntimeService(directory, [actor, decor, collider]);
        var decorScript = new NativeBehaviourProbe();
        var colliderScript = new NativeBehaviourProbe();
        session.AttachTrustedBehaviour(decor.Id, decorScript);
        session.AttachTrustedBehaviour(collider.Id, colliderScript);
        var pose = decorScript.Entity.Get<ProjectForge.GameSdk.Transform2D>();
        var next = pose with { X = 123, Y = -99, RotationDegrees = 47, ScaleY = 2 };
        decorScript.Entity.Set(next);
        var captured = session.CaptureSnapshot().Single(x => x.Id == decor.Id).Transform;
        if (decorScript.Entity.Get<ProjectForge.GameSdk.Transform2D>() != next || captured.PositionX != next.X ||
            captured.PositionY != next.Y || captured.RotationDegrees != next.RotationDegrees || captured.ScaleY != next.ScaleY ||
            colliderScript.Entity.TrySet(next) || decorScript.Entity.TrySet(next with { ScaleY = 11 }) ||
            decorScript.Entity.Get<ProjectForge.GameSdk.Transform2D>() != next || ForgeSceneTransform2D.Read(decor).PositionX != 12)
            throw new Exception("SDK native transform write or collider guard");
        var script = new NativeBehaviourProbe();
        session.AttachTrustedBehaviour(actor.Id, script);
        var authored = ForgeSceneTransform2D.Read(actor);
        if (!script.Created || script.Entity.Id.Value != actor.Id ||
            Math.Abs(script.Pose.X - authored.PositionX) > .001 || Math.Abs(script.Pose.Y - authored.PositionY) > .001)
            throw new Exception("Native behaviour could not read actual ECS transform");
        if (!script.WorldAccess.TryGetEntity(new(collider.Id), out var colliderHandle) || !colliderHandle.IsValid ||
            !script.WorldAccess.TryGetEntity(new(decor.Id), out var decorHandle) || decorHandle.WorldId != script.Entity.WorldId ||
            script.WorldAccess.TryGetEntity(new(Guid.NewGuid()), out _) ||
            !script.Entity.TryGet<ProjectForge.GameSdk.Sprite2D>(out var sprite) ||
            sprite.AssetPath != session.CaptureSnapshot().Single(x => x.Id == actor.Id).SpriteAssetPath ||
            decorHandle.TryGet<ProjectForge.GameSdk.Sprite2D>(out _) || script.Entity.TrySet(sprite) ||
            colliderHandle.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out _) ||
            decorHandle.TryGet<ProjectForge.GameSdk.PhysicsBody2D>(out _))
            throw new Exception("SDK same-world entity lookup or read-only native Sprite2D");
        using (var all = script.WorldAccess.Query<ProjectForge.GameSdk.Transform2D>())
        {
            var ids = new List<Guid>();
            foreach (var entity in all) ids.Add(entity.Id.Value);
            if (!ids.SequenceEqual(new[] { actor.Id, decor.Id, collider.Id })) throw new Exception("SDK ECS scene query order");
        }
        using (var sprites = script.WorldAccess.Query<ProjectForge.GameSdk.Transform2D, ProjectForge.GameSdk.Sprite2D>())
        {
            var ids = new List<Guid>();
            foreach (var entity in sprites) ids.Add(entity.Id.Value);
            if (!ids.SequenceEqual(new[] { actor.Id })) throw new Exception("SDK ECS sprite query");
        }
        try { session.AttachTrustedBehaviour(Guid.NewGuid(), new NativeBehaviourProbe()); throw new Exception("Unknown native entity accepted"); }
        catch (ArgumentException) { }
        var result = session.Update(1.0 / 30);
        if (script.Frames != 1 || script.Fixed != result.StepsExecuted || script.Starts != 1)
            throw new Exception("Native behaviour phase count");
        session.SetPaused(true);
        var before = script.Fixed;
        // The native ABI rejects ordinary frames on pause. Neither script phase may run on rejection.
        try
        {
            session.Update(.1);
            throw new Exception("Paused script world accepted an ordinary update");
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith("Forge_UpdateWorld failed (2):", StringComparison.Ordinal)) { }
        if (script.Fixed != before || script.Frames != 1) throw new Exception("Paused script tick");
        session.Step();
        if (script.Fixed != before + 1 || script.Frames != 1) throw new Exception("Explicit fixed script step");
        if (session.DrainBehaviourDiagnostics().Length != 0) throw new Exception("Unexpected script diagnostics");
        session.Dispose();
        if (!script.Destroyed || !script.LiveDuringDestroy || script.Entity.IsValid ||
            script.WorldAccess.TryGetEntity(new(decor.Id), out _) || decorHandle.IsValid ||
            script.Entity.TryGet<ProjectForge.GameSdk.Transform2D>(out _) || decorScript.Entity.TrySet(next))
            throw new Exception("Native behaviour disposal order or stale component read");
    }

    /// <summary>Trusted test-only fault; real project files cannot provide executable code.</summary>
    private sealed class DebugFaultProbe : ProjectForge.GameSdk.GameBehaviour
    {
        protected override void OnFixedUpdate(float seconds) => throw new InvalidOperationException("test-only callback fault");
    }

    /// <summary>F10 displays retained errors and healthy bindings while paused, without modifying the world.</summary>
    private static void VerifyScriptDebugger(string directory, ForgeSceneEntity actor)
    {
        using var world = new EngineRuntimeService(directory, [actor]);
        var healthy = new NativeBehaviourProbe();
        world.AttachTrustedBehaviour(actor.Id, healthy);
        world.AttachTrustedBehaviour(actor.Id, new DebugFaultProbe());
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
        try
        {
            world.SetPaused(true);
            preview.SetPlaybackState(true);
            preview.Render(world.CaptureSnapshot());
            if (preview.ScriptInspection is not null) throw new Exception("Script panel opened by default");
            world.Step();
            preview.Render(world.CaptureSnapshot()); // Error retained while hidden.
            world.Step();
            preview.Render(world.CaptureSnapshot());
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F10 });
            string report = preview.ScriptInspection ?? throw new Exception("Script F10 did not open");
            if (!report.Contains(nameof(DebugFaultProbe)) || !report.Contains(nameof(NativeBehaviourProbe)) ||
                !report.Contains(actor.Id.ToString("D")) || !report.Contains("test-only callback fault") ||
                !report.Contains("OnFixedUpdate") || !report.Contains(EditorLocalization.Get("ScriptDebugRunning")) ||
                !report.Contains(EditorLocalization.Get("ScriptDebugFaulted")) || healthy.Fixed != 2)
                throw new Exception("Script diagnostic view lost error or healthy lifecycle");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F10 });
            if (preview.ScriptInspection is not null || healthy.Fixed != 2)
                throw new Exception("Script panel close or unintended tick");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F10 });
            if (preview.ScriptInspection != report) throw new Exception("Hidden script history lost");
        }
        finally { preview.Close(); }
    }

    /// <summary>Exercises authored decoration settings, undo/redo, persistence, prefab and shared runtime.</summary>
    private async Task VerifyDecorBehavioursAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Decoration smoke");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var spin = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Spin", Enabled = true },
            new ForgeTransform2D(10, -5, 0, 1, 1));
        var bob = new SceneDecorBehaviour("bob", 1, 20).Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Bob", Enabled = true }, new ForgeTransform2D(0, 50, 0, 1, 1)));
        var blocked = new SceneDecorBehaviour("rotate", 90, 0).Write(SceneBox2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Blocked", Enabled = true }, new SceneBox2D(10, 10)));
        scene = scene with { Entities = [spin, bob, blocked] };
        await _projectService.SaveSceneAsync(project, scene);
        await ShowProjectAsync(project);
        RefreshHierarchy(spin.Id);
        if (!ApplyDecor.IsEnabled || ClearDecor.IsEnabled) throw new Exception("Decor selection defaults");
        DecorMode.SelectedIndex = 2;
        DecorRotation.Text = "60";
        DecorRadius.Text = "80";
        OnDecorBehaviourClick(ApplyDecor, new RoutedEventArgs());
        if (!DecorRadius.IsVisible || DecorFrequency.IsVisible ||
            SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == spin.Id)) is not { Mode: "orbit", Rate: 60, Amplitude: 80 })
            throw new Exception("Orbit authoring and active fields");
        MoveHistory(false);
        if (SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == spin.Id)).HasValue)
            throw new Exception("Orbit undo");
        DecorMode.SelectedIndex = 3;
        DecorMovementSpeed.Text = "120";
        OnDecorBehaviourClick(ApplyDecor, new RoutedEventArgs());
        var authoredMovement = _currentScene!.Entities.Single(e => e.Id == spin.Id);
        if (!DecorMovementSpeed.IsVisible || DecorRotation.IsVisible || DecorRadius.IsVisible ||
            SceneDecorBehaviour.Read(authoredMovement) is not { Mode: "input_move", Rate: 120, Amplitude: 0 } ||
            authoredMovement.Components.Single(c => c.TypeId == SceneDecorBehaviour.TypeId).SchemaVersion != 3)
            throw new Exception("Movement behaviour authoring and active fields");
        MoveHistory(false);
        if (SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == spin.Id)).HasValue)
            throw new Exception("Movement behaviour undo");
        DecorMode.SelectedIndex = 0;
        DecorRotation.Text = "90";
        OnDecorBehaviourClick(ApplyDecor, new RoutedEventArgs());
        if (SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == spin.Id)) is not { Mode: "rotate", Rate: 90 })
            throw new Exception("Decor authoring");
        MoveHistory(false);
        if (SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == spin.Id)).HasValue)
            throw new Exception("Decor undo");
        MoveHistory(true);
        var savedSpin = _currentScene!.Entities.Single(e => e.Id == spin.Id);
        if (SceneDecorBehaviour.Read(savedSpin) is not { Mode: "rotate" } || !ClearDecor.IsEnabled)
            throw new Exception("Decor redo");
        await _projectService.SaveSceneAsync(project, _currentScene);
        var loaded = await _projectService.LoadMainSceneAsync(project);
        if (SceneDecorBehaviour.Read(loaded.Entities.Single(e => e.Id == bob.Id)) is not { Mode: "bob", Rate: 1, Amplitude: 20 })
            throw new Exception("Decor save/load");
        var prefab = await _projectService.CreatePrefabAsync(project, "Spin decoration", savedSpin);
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (instance.Id == savedSpin.Id || SceneDecorBehaviour.Read(instance) != SceneDecorBehaviour.Read(savedSpin))
            throw new Exception("Decor prefab");
        RefreshHierarchy(blocked.Id);
        if (ApplyDecor.IsEnabled || !ClearDecor.IsEnabled) throw new Exception("Collider decor inspector guard");
        RefreshHierarchy(spin.Id);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var world = EngineRuntimeService.StartScene(directory, loaded.Entities, null, 180, "WASD"))
        {
            world.SetPaused(true);
            for (int tick = 0; tick < 15; tick++) world.Step();
            var snapshots = world.CaptureSnapshot();
            if (Math.Abs(snapshots.Single(e => e.Id == spin.Id).Transform.RotationDegrees - 22.5) > .001 ||
                Math.Abs(snapshots.Single(e => e.Id == bob.Id).Transform.PositionY - 70) > .001 ||
                snapshots.Single(e => e.Id == blocked.Id).Transform.RotationDegrees != 0 ||
                world.DrainBehaviourDiagnostics().Length != 0)
                throw new Exception("Built-in behaviours did not run through native ECS");
        }
        // F5 with the decorated object selected must not auto-assign it as the controlled player.
        StartPreview(directory, loaded.Entities, false);
        try
        {
            if (_runtimeService?.ControlledName is not null) throw new Exception("F5 selected decoration became a player");
        }
        finally { StopRuntime(); }
        OnDecorBehaviourClick(ClearDecor, new RoutedEventArgs());
        if (SceneDecorBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == spin.Id)).HasValue)
            throw new Exception("Decor remove");
    }

    private async Task VerifyExampleAsync(DirectoryInfo root)
    {
        VerifyUpdateArchive(root.FullName);
        VerifyGpuMeshDemo();
        await VerifyScene3DSearchAsync(root);
        await VerifyScene3DShortcutsAsync();
        await VerifyScene3DClipboardAsync();
        await VerifyScene3DArrayAsync();
        await VerifyScene3DBuiltInShapesAsync(root);
        await VerifyScene3DCollisionFiltersAsync(root);
        await VerifyScene3DSensorsAsync(root);
        await VerifyScene3DAuthorAsync(root);
        await VerifyScene3DPhysicsAsync(root);
        await VerifyScene3DCharacterAsync(root);
        await VerifyRay3DGraphAsync(root);
        await VerifyRay3DLabAsync(root);
        await VerifyColor3DGraphAsync(root);
        await VerifyVisible3DGraphAsync(root);
        await VerifyMotion3DGraphAsync(root);
        await VerifySpeed3DGraphAsync(root);
        await VerifyPosition3DGraphAsync();
        await VerifyPose3DGraphAsync();
        await VerifyRotation3DGraphAsync();
        await VerifyPosition3DSetGraphAsync();
        await VerifySphere3DGraphAsync(root);
        await VerifySphere3DLabAsync(root);
        await VerifyContact3DLabAsync(root);
        await VerifyPhysics3DLabAsync(root);
        await VerifyScene3DMotionAsync(root);
        await VerifyScene3DCameraAsync(root);
        await VerifyObjMeshAsync(root);
        await VerifyLab3DAsync(root);
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DGraphDecorOption"))throw new Exception("3D graph decor start-screen template");
        await VerifyGraphDecor3DAsync();
        await VerifyHudEditorAsync(root);
        await VerifyHudNineSliceAsync(root);
        await VerifyHudFrameExampleAsync(root);
        await VerifyRuntimeAppearanceComparisonAsync(root);
        await VerifyRuntimeAppearanceTransferAsync(root);
        await VerifyRuntimeAppearanceTrialAsync(root);
        await VerifyRuntimeLightingComparisonAsync(root);
        await VerifyRuntimeLightingTrialAsync(root);
        await VerifyRuntimeFrameProfilerAsync(root);
        await VerifyRuntimePoseComparisonAsync(root);
        await VerifyRuntimePoseTransferAsync(root);
        await VerifyRuntimePoseBatchAsync(root);
        await VerifyRuntimePosePickAsync(root);
        await VerifyRuntimePoseTrialAsync(root);
        await VerifyRuntimePoseDragAsync(root);
        await VerifyGraphEditorAsync(root);
        await VerifyGraphNodeNotesAsync(root);
        await VerifyGraphFunctionsAsync(root);
        await VerifyGraphFunctionWorkflowAsync(root);
        await VerifyGraphFunctionParametersAsync(root);
        await VerifyGraphFunctionLibraryAsync(root);
        await VerifyGraphFunctionRecipesAsync(root);
        await VerifyGraphMeasuredLayoutAsync(root);
        await VerifyGraphFunctionTraceAsync(root);
        await VerifyGraphEventHistoryAsync(root);
        await VerifyGraphBreakpointAsync(root);
        await VerifyAdventureAsync();
        await VerifyTemplateCopiesAsync(root);
        await VerifyCameraExampleAsync(root);
        await VerifyDecorBehavioursAsync(root);
        await VerifyDecorExampleAsync(root);
        await VerifySpriteAuditAsync(root);
        await VerifyMaterialAuditAsync(root);
        await VerifyDependencySearchAsync(root);
        await VerifySceneDependencySearchAsync(root);
        await VerifyMaterialPrefabAsync(root);
        await VerifyMaterialLibrarySearchCopyAsync();
        await VerifyMaterialPhysicsAsync(root);
        await VerifyGroupMaterialPhysicsAsync(root);
        await VerifyMaterialSurfaceAudioAsync(root);
        await VerifyProjectInspectionAsync(root);
        await VerifyLocalAiAsync(root);
        await VerifyPlayerSpeedGraphAsync(root);
        await VerifyImpulseGraphAsync(root);
        await VerifyContactGraphAsync(root);
        await VerifySensorGraphAsync(root);
        await VerifyRayGraphAsync(root);
        await VerifyAreaGraphAsync(root);
        await VerifyJointGraphAsync(root);
        await VerifyBodyMotionAsync(root);
        await VerifyDistanceJointSceneAsync(root);
        await VerifyContactExampleAsync(root);
        await VerifyRayExampleAsync(root);
        await VerifyAreaExampleAsync(root);
        await VerifyJointExampleAsync(root);
        await VerifyMotionExampleAsync(root);
        await VerifyOpacityGraphAsync(root);
        await VerifyAnimationGraphAsync(root);
        await VerifyAnimationLibraryAsync(root);
        await VerifyAnimationTimelineAsync(root);
        await VerifyAnimationTimelineEditAsync(root);
        await VerifyAnimationHoldsAsync(root);
        await VerifyAnimationCompletionAsync(root);
        await VerifyAnimationCompletionEventAsync(root);
        await VerifyAnimationMarkersAsync(root);
        await VerifyAnimationMarkerEventAsync(root);
        await VerifyAnimationLabAsync(root);
        await VerifyAnimationTransitionBoardAsync(root);
        await VerifyAnimationStateReadAsync(root);
        await VerifyAnimationInspectionAsync(root);
        if (Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D") == "1")
        {
            var collect = await _projectService.OpenAsync(Path.GetFullPath("out/physics-examples/Box2D/../Collect/Project.forgeproj"));
            var collectScene = await _projectService.LoadSceneAsync(collect, "Main.forgeScene");
            if (collectScene.Entities.Count(e => SceneBox2D.Read(e)?.TriggerAction == 1) != 2)
                throw new Exception("Collect sample");
            await VerifyGameExportAsync(root.FullName, collect, collectScene);
            var demoPath = Path.GetFullPath("out/physics-examples/Box2D");
            var demo = await _projectService.OpenAsync(Path.Combine(demoPath, "Project.forgeproj"));
            var level = await _projectService.LoadSceneAsync(demo, "Main.forgeScene");
            if (level.Entities.Count(e => SceneBox2D.Read(e)?.Dynamic == true) != 3)
                throw new Exception("Physics demo bodies");
            using var demoPhysics = new EngineRuntimeService(demoPath, level.Entities);
            for (int tick = 0; tick < 180; tick++) demoPhysics.Update(1.0 / 60);
            if (demoPhysics.CaptureSnapshot().Any(e => !double.IsFinite(e.Transform.PositionY) || e.Transform.PositionY > 125))
                throw new Exception("Physics demo fall through floor");
        }
        var source = Path.GetFullPath("samples/2D-Demo");
        var target = Path.Combine(root.FullName, "2D пример");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }

        var project = await _projectService.OpenAsync(Path.Combine(target, "Project.forgeproj"));
        await ShowProjectAsync(project);
        var scene = _currentScene ?? throw new Exception("Example scene missing");
        if (!CheckpointAutosaveInput.IsEnabled || CheckpointAutosaveInput.IsChecked == true)
            throw new Exception("Default autosave editor option");
        CheckpointAutosaveInput.IsChecked = true;
        OnCheckpointAutosaveClick(CheckpointAutosaveInput, new RoutedEventArgs());
        if (!SceneCheckpointAutosave.Read(_currentScene)) throw new Exception("Autosave editor toggle");
        await _projectService.SaveSceneAsync(project, _currentScene!);
        if (!SceneCheckpointAutosave.Read(await _projectService.LoadMainSceneAsync(project)))
            throw new Exception("Autosave setting did not round-trip");
        MoveHistory(false);
        if (CheckpointAutosaveInput.IsChecked == true || SceneCheckpointAutosave.Read(_currentScene))
            throw new Exception("Autosave editor undo");
        MoveHistory(true);
        if (CheckpointAutosaveInput.IsChecked != true || !SceneCheckpointAutosave.Read(_currentScene))
            throw new Exception("Autosave editor redo");
        MoveHistory(false);
        await _projectService.SaveSceneAsync(project, _currentScene!);
        ResetHistory();
        var player = ScenePlayer.Read(scene);
        var camera = SceneCamera.Read(scene);
        if (scene.Entities.Length != 4 || player.Id is not Guid playerId ||
            player.Speed != 180 || camera.Target != playerId || SceneMovementKeys.Read(scene) != "WASD")
            throw new Exception("Example settings");
        var robot = scene.Entities.Single(entity => entity.Id == playerId);
        VerifyNativeBehaviours(target, robot);
        VerifyScriptDebugger(target, robot);
        await VerifySceneLabelsAsync(target, camera);
        VerifyCollisionPreview(target, robot);
        await VerifyMaskEditorAsync(project, robot);
        var clip = SceneSpriteAnimation.Read(robot) ?? throw new Exception("Example animation missing");
        if (clip.Frames.Length != 2 || clip.FramesPerSecond != 6 || !clip.Loop ||
            clip.Frames[0] == clip.Frames[1] || clip.Frames.Any(path => GetSpriteBitmap(path) is null))
            throw new Exception("Example animation assets");
        foreach (var entity in scene.Entities)
            if (ForgeSceneSprite2D.ReadAssetPath(entity) is not string path || GetSpriteBitmap(path) is null)
                throw new Exception("Example sprite missing");
        var prefab = await _projectService.InstantiatePrefabAsync(project, "Crystal.forgePrefab");
        if (scene.Entities.Any(e => e.Id == prefab.Id) ||
            ForgeSceneSprite2D.ReadAssetPath(prefab) != "Assets/Sprites/crystal.png")
            throw new Exception("Example prefab");
        await Task.Delay(150);
        CaptureEditorView("sample");

        OnRunClick(this, new RoutedEventArgs());
        var runtime = _runtimeService ?? throw new Exception("Example F5 failed");
        var preview = _runtimePreview ?? throw new Exception("Example preview missing");
        OnPauseRuntimeClick(this, new RoutedEventArgs());
        runtime.SetPreviewFocus(true);
        await VerifyPreviewTextAsync(preview);
        preview.Render(runtime.CaptureSnapshot());
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F8 });
        if (!preview.PhysicsVisible || preview.VisibleParts < 4) throw new Exception("F8 collider display");
        await Task.Delay(100);
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F8 });
        if (preview.PhysicsVisible || preview.VisibleParts != 0) throw new Exception("F8 collider cleanup");
        var focusBeforeInspection = preview.CameraCenter;
        var targetName = runtime.CaptureSnapshot().Single(e => e.Id == playerId).Name;
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F9 });
        if (preview.CameraInspection?.Contains(targetName, StringComparison.Ordinal) != true ||
            preview.CameraCenter != focusBeforeInspection || preview.PhysicsVisible)
            throw new Exception("F9 live target inspection");
        await Task.Delay(100);
        CaptureTestWindow(preview, "camera-inspection");
        preview.ToggleFollowCamera();
        if (preview.CameraInspection?.Contains(EditorLocalization.Get("CameraFree"), StringComparison.Ordinal) != true)
            throw new Exception("F9 free camera label");
        preview.ToggleFollowCamera();
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F9 });
        if (preview.CameraInspection != null) throw new Exception("F9 overlay cleanup");
        var initial = runtime.CaptureSnapshot();
        var initialRobot = initial.Single(e => e.Id == playerId);
        if (!preview.FollowingCamera || initialRobot.SpriteAssetPath != clip.Frames[0])
            throw new Exception("Example initial preview");
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.D });
        for (var i = 0; i < 10; i++) OnStepRuntimeClick(this, new RoutedEventArgs());
        var moved = runtime.CaptureSnapshot().Single(e => e.Id == playerId);
        if (Math.Abs(moved.Transform.PositionX - initialRobot.Transform.PositionX - 30) > 0.00001 ||
            moved.SpriteAssetPath != clip.Frames[1] ||
            Math.Abs(preview.CameraCenter.X - moved.Transform.PositionX) > 0.00001)
            throw new Exception("Example combined movement, animation and follow");
        preview.ToggleFollowCamera();
        var freeCenter = preview.CameraCenter;
        for (var i = 0; i < 10; i++) OnStepRuntimeClick(this, new RoutedEventArgs());
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, PhysicalKey = PhysicalKey.D });
        var final = runtime.CaptureSnapshot();
        var finalRobot = final.Single(e => e.Id == playerId);
        if (preview.FollowingCamera || !preview.CameraCenter.Equals(freeCenter) ||
            finalRobot.SpriteAssetPath != clip.Frames[0] ||
            Math.Abs(finalRobot.Transform.PositionX - initialRobot.Transform.PositionX - 60) > 0.00001 ||
            initial.Where(e => e.Id != playerId).Any(e => final.Single(f => f.Id == e.Id) != e))
            throw new Exception("Example loop, free camera or fixed landmarks");
        preview.ToggleFollowCamera();
        if (!preview.FollowingCamera || Math.Abs(preview.CameraCenter.X - finalRobot.Transform.PositionX) > 0.00001)
            throw new Exception("Example re-enable follow");
        StopRuntime();
        if (HasChanges || !await SaveCurrentAsync()) throw new Exception("Example save");
        await VerifyMotionModeAsync(project, playerId, clip);
        VerifySheetImport(project, playerId, clip with { MotionOnly = true });
        if (!await SaveCurrentAsync()) throw new Exception("Sheet animation save");
        var saved = await _projectService.LoadMainSceneAsync(project);
        if (SceneSpriteAnimation.Read(saved.Entities.Single(e => e.Id == playerId))?.Frames.Length != 6)
            throw new Exception("Sheet animation persistence");

    }

    /// <summary>Checks frame order edits, versioned motion playback, pause/step, focus loss and preview bounds.</summary>
    private async Task VerifyMotionModeAsync(ForgeProjectManifest project, Guid playerId, SceneSpriteAnimation original)
    {
        RefreshHierarchy(playerId);
        AnimationFrameList.SelectedIndex = 1;
        if (!MoveAnimationFrameUp.IsEnabled || MoveAnimationFrameDown.IsEnabled)
            throw new Exception("Frame reorder controls");
        OnAnimationClick(MoveAnimationFrameUp, new RoutedEventArgs());
        if (!SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))!.Frames
            .SequenceEqual(original.Frames.Reverse()))
            throw new Exception("Frame move up");
        MoveHistory(false);
        if (!SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))!.Frames
            .SequenceEqual(original.Frames))
            throw new Exception("Frame order undo");
        MoveHistory(true);
        AnimationFrameList.SelectedIndex = 0;
        OnAnimationClick(MoveAnimationFrameDown, new RoutedEventArgs());
        if (!SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))!.Frames
            .SequenceEqual(original.Frames))
            throw new Exception("Frame move down");

        AnimationMotionOnly.IsChecked = true;
        OnAnimationClick(ApplyAnimation, new RoutedEventArgs());
        if (SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))?.MotionOnly != true)
            throw new Exception("Motion mode edit");
        MoveHistory(false);
        if (SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))?.MotionOnly != false)
            throw new Exception("Motion mode undo");
        MoveHistory(true);
        if (!await SaveCurrentAsync()) throw new Exception("Motion mode save");
        var saved = await _projectService.LoadMainSceneAsync(project);
        var robot = saved.Entities.Single(e => e.Id == playerId);
        if (SceneSpriteAnimation.Read(robot)?.MotionOnly != true ||
            robot.Components.Single(c => c.TypeId == SceneSpriteAnimation.TypeId).SchemaVersion != 2)
            throw new Exception("Motion mode reload");
        var root = Path.GetDirectoryName(project.ProjectFilePath)!;
        var template = await _projectService.CreatePrefabAsync(project, "Motion test", robot);
        if (SceneSpriteAnimation.Read(await _projectService.InstantiatePrefabAsync(project, template))?.MotionOnly != true)
            throw new Exception("Motion prefab persistence");

        OnRunClick(this, new RoutedEventArgs());
        var runtime = _runtimeService ?? throw new Exception("Motion preview");
        var preview = _runtimePreview ?? throw new Exception("Motion window");
        OnPauseRuntimeClick(this, new RoutedEventArgs());
        runtime.SetPreviewFocus(true);
        for (var i = 0; i < 10; i++) OnStepRuntimeClick(this, new RoutedEventArgs());
        if (runtime.CaptureSnapshot().Single(e => e.Id == playerId).SpriteAssetPath != original.Frames[0])
            throw new Exception("Idle animation advanced");
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.D });
        for (var i = 0; i < 10; i++) OnStepRuntimeClick(this, new RoutedEventArgs());
        if (runtime.CaptureSnapshot().Single(e => e.Id == playerId).SpriteAssetPath != original.Frames[1])
            throw new Exception("Moving animation did not advance");
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, PhysicalKey = PhysicalKey.D });
        if (runtime.CaptureSnapshot().Single(e => e.Id == playerId).SpriteAssetPath != original.Frames[1])
            throw new Exception("Paused release changed animation before step");
        OnStepRuntimeClick(this, new RoutedEventArgs());
        if (runtime.CaptureSnapshot().Single(e => e.Id == playerId).SpriteAssetPath != original.Frames[0])
            throw new Exception("Stopped animation did not reset");
        preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.D });
        for (var i = 0; i < 10; i++) OnStepRuntimeClick(this, new RoutedEventArgs());
        runtime.SetPreviewFocus(false);
        OnStepRuntimeClick(this, new RoutedEventArgs());
        if (runtime.CaptureSnapshot().Single(e => e.Id == playerId).SpriteAssetPath != original.Frames[0])
            throw new Exception("Unfocused animation did not reset");
        StopRuntime();

        var boundaryRobot = ForgeSceneTransform2D.Write(robot, ForgeTransform2D.Default with { PositionX = 9999 });
        boundaryRobot = (original with { FramesPerSecond = 60, MotionOnly = true }).Write(boundaryRobot);
        using var boundary = new EngineRuntimeService(root, [boundaryRobot]);
        boundary.ConfigureMovement(boundaryRobot, 180, "WASD");
        boundary.SetPaused(true);
        boundary.SetPreviewFocus(true);
        boundary.SetMovementKey(3, true);
        boundary.Step();
        if (boundary.CaptureSnapshot().Single().SpriteAssetPath != original.Frames[1])
            throw new Exception("Actual movement at boundary");
        boundary.Step();
        if (boundary.CaptureSnapshot().Single().SpriteAssetPath != original.Frames[0])
            throw new Exception("Clamped animation did not reset");
    }

    /// <summary>Checks box gestures, grid placement, group nudges and a clean undo baseline.</summary>
    private async Task VerifyViewportToolsAsync(ForgeSceneEntity a, ForgeSceneEntity b, ForgeTransform2D ta, ForgeTransform2D tb)
    {
        var before = _currentScene!;
        var pa = ScreenCenter(ta);
        var pb = ScreenCenter(tb);
        var pad = new Vector(8, 8);
        StartBox(pb + pad, false);
        UpdateBox(pa - pad);
        await Task.Delay(150);
        if (_marquee is null || _marquee.Bounds.Width < 1 || _marquee.Bounds.Height < 1)
            throw new Exception("Marquee has no visible bounds");
        CaptureEditorView("marquee");
        FinishBox(null);
        if (_selectedEntityId != b.Id || _marquee is not null) throw new Exception("Box cancel");
        StartBox(pa + pad, false);
        FinishBox(pa - pad);
        if (_selectedEntityId != a.Id) throw new Exception("Reverse drag");
        StartBox(pb - pad, true);
        FinishBox(pb + pad);
        if (!SelectedIds().ToHashSet().SetEquals([a.Id, b.Id]) || !ReferenceEquals(before, _currentScene))
            throw new Exception("Additive selection");
        OnGridOption(new MenuItem { Tag = "32" }, new RoutedEventArgs());
        if (SnapWorld(-19) != -32 || PlacementTransform(ScreenCenter(new ForgeTransform2D(19, -19, 0, 1, 1)), true)
            is not { PositionX: 32, PositionY: -32 }) throw new Exception("Shared snap interval");
        OnGridOption(GridVisibility, new RoutedEventArgs());
        if (SceneGridCanvas.Children.Count != 0) throw new Exception("Grid visibility");
        OnGridOption(GridVisibility, new RoutedEventArgs());
        OnSnapGroup(this, new RoutedEventArgs());
        var snappedA = ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e => e.Id == a.Id));
        var snappedB = ForgeSceneTransform2D.Read(_currentScene.Entities.Single(e => e.Id == b.Id));
        if (snappedA.PositionX % 32 != 0 || snappedA.PositionY % 32 != 0 ||
            snappedB.PositionX - snappedA.PositionX != tb.PositionX - ta.PositionX ||
            snappedB.PositionY - snappedA.PositionY != tb.PositionY - ta.PositionY)
            throw new Exception("Snap group spacing");
        if (!ReferenceEquals(before, _currentScene)) MoveHistory(false);
        if (!NudgeSelection(Key.Left, false) || !NudgeSelection(Key.Down, true) ||
            ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e => e.Id == a.Id)) != GroupTranslation(ta, -1, 32) ||
            ForgeSceneTransform2D.Read(_currentScene.Entities.Single(e => e.Id == b.Id)) != GroupTranslation(tb, -1, 32))
            throw new Exception("Group nudge");
        MoveHistory(false);
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Undo nudges");
        OnGridOption(new MenuItem { Tag = "16" }, new RoutedEventArgs());
        RefreshHierarchy(b.Id);
    }

    /// <summary>Verifies multi-selection, shared translation, bounds, history and group deletion.</summary>
    private async Task VerifyGroupSelectionAsync(Guid original, Guid copy)
    {
        var before = _currentScene!;
        var a = before.Entities.Single(e => e.Id == original);
        var b = before.Entities.Single(e => e.Id == copy);
        var tA = ForgeSceneTransform2D.Read(a);
        var tB = ForgeSceneTransform2D.Read(b);
        var zoom = _cameraZoom;
        RefreshHierarchy(copy);
        var outside = Guid.NewGuid();
        var family = CopyObjects([a with { ParentId = outside }, b with { ParentId = a.Id }]);
        if (family[0].ParentId != outside || family[1].ParentId != family[0].Id ||
            CopyOffset(9970, 9998) != -24 || CopyOffset(-10000, 10000) != 0)
            throw new Exception("Copy links and limits");
        await VerifyViewportToolsAsync(a, b, tA, tB);
        // The viewport toggles an additional selection; the list displays both members.
        ToggleSelection(original);
        if (!SelectedIds().ToHashSet().SetEquals([original, copy]) ||
            SceneHierarchyList.SelectedItems!.Count != 2 || _selectedEntityId is not null ||
            SelectedObjectNameInput.IsEnabled || TransformXInput.IsEnabled)
            throw new Exception("Group selection");
        DuplicateSelection();
        var duplicates = _currentScene!.Entities[^2..];
        if (_currentScene.Entities.Length != before.Entities.Length + 2 ||
            !SelectedIds().ToHashSet().SetEquals(duplicates.Select(e => e.Id)) ||
            ForgeSceneTransform2D.Read(duplicates[0]) != GroupTranslation(tA, 24, 24) ||
            ForgeSceneTransform2D.Read(duplicates[1]) != GroupTranslation(tB, 24, 24))
            throw new Exception("Duplicate selection in layer order");
        var layered = _currentScene;
        RefreshHierarchy(original);
        var popup = ShowLayerMenu(ScreenCenter(ForgeSceneTransform2D.Read(duplicates[0])));
        await Task.Delay(100);
        if (popup is null || !popup.IsOpen || _selectedEntityId != duplicates[0].Id ||
            popup.Items.Count < 8) throw new Exception("Context menu on topmost object");
        popup.Close();
        RefreshHierarchy(selectionIds: duplicates.Select(item => item.Id).ToArray());
        OnLayerClick(ToBack, new RoutedEventArgs());
        if (!_currentScene!.Entities.Take(2).SequenceEqual(duplicates) || LowerLayer.IsEnabled || !RaiseLayer.IsEnabled)
            throw new Exception("Send group to back");
        OnLayerClick(RaiseLayer, new RoutedEventArgs());
        if (!_currentScene.Entities.Skip(1).Take(2).SequenceEqual(duplicates))
            throw new Exception("Raise stable group");
        MoveHistory(false);
        MoveHistory(false);
        if (!ReferenceEquals(layered, _currentScene)) throw new Exception("Layer undo");
        OnViewStateClick(LockButton, new RoutedEventArgs());
        NudgeSelection(Key.Left, false);
        OnDeleteObjectClick(this, new RoutedEventArgs());
        OnLayerClick(ToBack, new RoutedEventArgs());
        if (!ReferenceEquals(layered, _currentScene) || duplicates.Any(e => CanPick(e.Id)) || ToBack.IsEnabled)
            throw new Exception("Protected selection");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        OnViewStateClick(VisibilityButton, new RoutedEventArgs());
        if (duplicates.Any(e => CanPick(e.Id)) || !LayerState.IsVisible ||
            SceneCanvas.Children.OfType<Border>().Any(bdr => bdr.Tag is Guid id && duplicates.Any(d => d.Id == id)))
            throw new Exception("Hidden layers");
        OnViewStateClick(RevealAll, new RoutedEventArgs());
        if (!ReferenceEquals(layered, _currentScene) || duplicates.Any(e => !CanPick(e.Id)) || LayerState.IsVisible)
            throw new Exception("Restore editor visibility");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || SelectedIds().Length != 2) throw new Exception("Undo copies");
        MoveHistory(true);
        if (_currentScene!.Entities[^1].Id != duplicates[1].Id) throw new Exception("Redo copies");
        SelectVisibleObjects();
        OnArrangeClick(ArrangeRow, new RoutedEventArgs());
        if (_currentScene!.Entities.Select(e => ForgeSceneTransform2D.Read(e).PositionY).Distinct().Count() != 1)
            throw new Exception("Align row");
        MoveHistory(false);
        OnArrangeClick(SpaceX, new RoutedEventArgs());
        var xs = _currentScene!.Entities.Select(e => ForgeSceneTransform2D.Read(e).PositionX).OrderBy(x => x).ToArray();
        if (Math.Abs(xs[1] - xs[0] - (xs[^1] - xs[0]) / (xs.Length - 1)) > 1e-6)
            throw new Exception("Even spacing");
        MoveHistory(false);
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Undo arrangement");
        ToggleSelection(original);
        if (_selectedEntityId != copy || SceneHierarchyList.SelectedItems.Count != 1)
            throw new Exception("Group deselection");
        // The hierarchy is also a genuine multi-select list.
        SceneHierarchyList.SelectedItems.Add(a);
        await Task.Delay(100);
        if (SelectedIds().Length != 2 || _selectedEntityId is not null) throw new Exception("Hierarchy group selection");
        var previousOffset = _cameraOffset;
        CopySelection(true);
        if (_currentScene!.Entities.Length != before.Entities.Length - 2 || !PasteObjectsMenu.IsEnabled)
            throw new Exception("Cut group");
        MoveHistory(false);
        _cameraZoom = 2;
        _cameraOffset = new Point(-80, 36);
        PasteSelection(false);
        var inserted = _currentScene!.Entities[^2..];
        var firstPaste = ForgeSceneTransform2D.Read(inserted[0]);
        var lastPaste = ForgeSceneTransform2D.Read(inserted[1]);
        if (firstPaste.PositionX + lastPaste.PositionX != 80 || firstPaste.PositionY + lastPaste.PositionY != -36 ||
            lastPaste.PositionX - firstPaste.PositionX != tB.PositionX - tA.PositionX ||
            inserted[0].Name != a.Name || inserted[1].Name != b.Name)
            throw new Exception("Paste camera center");
        FocusSelection();
        MoveHistory(false);
        PasteSelection(true);
        if (ForgeSceneTransform2D.Read(_currentScene!.Entities[^2]) != tA ||
            _currentScene.Entities[^2].Id == inserted[0].Id || SelectedIds().Length != 2)
            throw new Exception("Paste original coordinates");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Clipboard undo");
        _cameraOffset = previousOffset;
        _cameraZoom = 2;
        var center = ScreenCenter(tB);
        BeginTransform(b, center, DragTool.Move);
        PreviewTransform(center + new Vector(32, -20), false);
        PreviewTransform(center + new Vector(48, -30), false);
        FinishTransform(false);
        var movedA = ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e => e.Id == original));
        var movedB = ForgeSceneTransform2D.Read(_currentScene.Entities.Single(e => e.Id == copy));
        if (movedA != GroupTranslation(tA, 24, -15) || movedB != GroupTranslation(tB, 24, -15) ||
            SelectedIds().Length != 2)
            throw new Exception("Shared group move");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || SelectedIds().Length != 2) throw new Exception("Group undo");
        MoveHistory(true);
        if (ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e => e.Id == copy)) != movedB ||
            SelectedIds().Length != 2) throw new Exception("Group redo");
        MoveHistory(false);
        BeginTransform(b, center, DragTool.Move);
        PreviewTransform(center + new Vector(35, 18), true);
        var snapA = ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e => e.Id == original));
        var snapB = ForgeSceneTransform2D.Read(_currentScene.Entities.Single(e => e.Id == copy));
        if (snapB.PositionX % 16 != 0 || snapB.PositionY % 16 != 0 ||
            snapB.PositionX - snapA.PositionX != tB.PositionX - tA.PositionX ||
            snapB.PositionY - snapA.PositionY != tB.PositionY - tA.PositionY)
            throw new Exception("Group snap must preserve offsets");
        FinishTransform(true);
        if (!ReferenceEquals(before, _currentScene) || !RedoMenu.IsEnabled) throw new Exception("Cancel group drag");
        var bounds = LimitGroupDelta([new ForgeTransform2D(-9990, 0, 0, 1, 1),
            new ForgeTransform2D(9990, 9995, 0, 1, 1)], 500, 500);
        if (bounds != (10d, 5d)) throw new Exception("Shared group bounds");
        OnDeleteObjectClick(this, new RoutedEventArgs());
        if (_currentScene!.Entities.Any(e => e.Id == original || e.Id == copy) || SelectedIds().Length != 0)
            throw new Exception("Group deletion");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || SelectedIds().Length != 2)
            throw new Exception("Group deletion undo");
        SceneHierarchySearch.Text = "КОПИЯ";
        await Task.Delay(100);
        SelectVisibleObjects();
        if (_selectedEntityId != copy || SelectedIds().Length != 1) throw new Exception("Group filter exclusion");
        SceneHierarchySearch.Text = "";
        await Task.Delay(100);
        _cameraZoom = zoom;
        RefreshHierarchy(copy);
    }

    /// <summary>Exercise shared-center rotation/scale in a real window, with exact right angles and atomic bounds.</summary>
    private async Task VerifyGroupPivotAsync(DirectoryInfo root)
    {
        // A whole turn or translation alone must not round coordinates; validate overflow and zero scale.
        var precise = new ForgeTransform2D(0.123456789, 0.987654321, 17.234567, 1.234567, 0.7654321);
        if (!new GroupPivotTransform(0, 0, 360, 1).TryApply(precise, (5, 5), out var fullTurn) ||
            fullTurn != (precise with { RotationDegrees = precise.RotationDegrees + 360 }) ||
            !new GroupPivotTransform(0, 32, 0, 1).TryApply(precise, (5, 5), out var translated) ||
            translated != (precise with { PositionY = precise.PositionY + 32 }) ||
            new GroupPivotTransform(0, 0, 0, 0).TryApply(precise, (5, 5), out _) ||
            new GroupPivotTransform(10001, 0, 0, 1).TryApply(precise, (5, 5), out _) ||
            new GroupPivotTransform(0, 0, 90, 1e308).TryApply(precise, (5, 5), out _))
            throw new Exception("Group pivot geometry identity or bound");
        var project = await _projectService.CreateAsync(root.FullName, "Group pivot tools");
        await ShowProjectAsync(project);
        var ids = new Guid[4];
        for (int i = 0; i < ids.Length; i++)
        {
            OnAddObjectClick(this, new RoutedEventArgs());
            ids[i] = _selectedEntityId!.Value;
        }
        var a = ids[0]; var b = ids[1]; var c = ids[2]; var d = ids[3];
        var group = ids.Take(3).ToArray();
        var poses = new Dictionary<Guid, ForgeTransform2D> {
            [a] = new(0, 0, 5, 1, 2), [b] = new(10, 0, -30, 4, 1), [c] = new(0, 10, 45, 0.5, 0.75),
            [d] = precise
        };
        var presentation = SceneSpritePresentation.Default with { OpacityPercent = 72 };
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            ForgeSceneTransform2D.Write(e.Id == a ? presentation.Write(e) : e, poses[e.Id])).ToArray() };
        RefreshHierarchy(selectionIds: group);
        if (!await SaveCurrentAsync()) throw new Exception("Group pivot fixture save");
        ResetHistory(); RefreshHierarchy(selectionIds: group);
        var baseline = _currentScene!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        ForgeTransform2D Pose(Guid id) => ForgeSceneTransform2D.Read(Entity(id));
        var unrelated = Entity(d);
        async Task WaitFor(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100; i++) { if (ready()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        async Task<GroupPivotWindow> Open()
        {
            GroupPivotButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => OwnedWindows.OfType<GroupPivotWindow>().Any(w => w.IsVisible), "Group pivot dialog unavailable");
            return OwnedWindows.OfType<GroupPivotWindow>().Single(w => w.IsVisible);
        }
        T Find<T>(GroupPivotWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Apply(GroupPivotWindow dialog)
        {
            var action = Find<Button>(dialog, "GroupPivotApply");
            await WaitFor(() => action.IsEnabled, "Group pivot apply disabled");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible && !_confirming, "Group pivot dialog did not finish");
        }
        if (!GroupPivotButton.IsVisible || !GroupPivotButton.IsEnabled || !GroupPivotMenu.IsEnabled)
            throw new Exception("Group pivot action unavailable");
        var dialog = await Open();
        var apply = Find<Button>(dialog, "GroupPivotApply");
        if (Find<TextBlock>(dialog, "GroupPivotCenter").Text != EditorLocalization.Format("GroupPivotCenter", "5", "5") ||
            apply.IsEnabled) throw new Exception("Group pivot center or neutral fields");
        Find<TextBox>(dialog, "GroupPivotShiftX").Text = "5";
        Find<TextBox>(dialog, "GroupPivotShiftY").Text = "-3";
        Find<TextBox>(dialog, "GroupPivotAngle").Text = "45*2";
        var scale = Find<TextBox>(dialog, "GroupPivotScale");
        scale.Text = "3"; // b's scale would exceed 10.
        await WaitFor(() => apply.IsEnabled, "Group pivot apply unavailable");
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "GroupPivotError").Text), "Invalid group pivot was not reported");
        if (!dialog.IsVisible || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Invalid group pivot applied partially");
        scale.Text = "2";
        await Apply(dialog);
        var expectedA = new ForgeTransform2D(20, -8, 95, 2, 4);
        var expectedB = new ForgeTransform2D(20, 12, 60, 8, 2);
        var expectedC = new ForgeTransform2D(0, -8, 135, 1, 1.5);
        if (Pose(a) != expectedA || Pose(b) != expectedB || Pose(c) != expectedC || Entity(d) != unrelated ||
            SceneSpritePresentation.Read(Entity(a)) != presentation || !SelectedIds().ToHashSet().SetEquals(group))
            throw new Exception("Group pivot positions, angles, scale, metadata or selection");
        var changed = _currentScene;
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || !RedoMenu.IsEnabled)
            throw new Exception("Group pivot undo must be atomic");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group pivot redo");
        dialog = await Open();
        Find<TextBox>(dialog, "GroupPivotScale").Text = "1";
        await Apply(dialog);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Neutral group pivot recorded a change");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Neutral group pivot created undo");
        MoveHistory(true);
        RefreshHierarchy(a);
        OnViewStateClick(LockButton, new RoutedEventArgs());
        RefreshHierarchy(selectionIds: group);
        if (!GroupPivotButton.IsVisible || GroupPivotButton.IsEnabled || GroupPivotMenu.IsEnabled)
            throw new Exception("Group pivot did not respect a locked member");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!GroupPivotButton.IsEnabled || !await SaveCurrentAsync()) throw new Exception("Group pivot unlock/save");
        await ShowProjectAsync(project);
        if (Pose(a) != expectedA || Pose(b) != expectedB || Pose(c) != expectedC || Pose(d) != precise ||
            GroupPivotButton.IsVisible || GroupPivotMenu.IsEnabled) throw new Exception("Group pivot save/reopen");
    }

    /// <summary>Exercise group appearance fields, mixed values, material safeguards and atomic scene history.</summary>
    private async Task VerifyGroupAppearanceAsync(DirectoryInfo root)
    {
        var red = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Red shared", Tint = "#CC4433", Opacity = 70 };
        var blue = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Blue shared", Tint = "#2233CC", Opacity = 70 };
        var project = (await _projectService.CreateAsync(root.FullName, "Group appearance tools")) with { Materials = [red, blue] };
        await _projectService.SaveAsync(project);
        await ShowProjectAsync(project);
        var ids = new Guid[4];
        for (int i = 0; i < ids.Length; i++)
        {
            OnAddObjectClick(this, new RoutedEventArgs()); ids[i] = _selectedEntityId!.Value;
        }
        var a = ids[0]; var b = ids[1]; var c = ids[2]; var d = ids[3];
        var group = ids.Take(3).ToArray();
        var originalA = SceneSpritePresentation.Default with { ParallaxYPercent = 80, RenderLayer = 1, MirrorFlags = 2 };
        var originalB = SceneSpritePresentation.Default with { OpacityPercent = 25, RenderLayer = 7, SortOffsetY = -7, BlendMode = 1 };
        var originalC = SceneSpritePresentation.Default with { RenderLayer = -2, MirrorFlags = 1 };
        var originalD = SceneSpritePresentation.Default with { OpacityPercent = 93, RenderLayer = 42, TintRgb = 0x123456 };
        var pose = new ForgeTransform2D(0.123456, -8.987654, 30.25, 1.1, 0.9);
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            ForgeSceneTransform2D.Write(e.Id == a ? SceneMaterials.Assign(originalA.Write(e), red) :
                e.Id == b ? originalB.Write(e) : e.Id == c ? SceneMaterials.Assign(originalC.Write(e), blue) : originalD.Write(e), pose)).ToArray() };
        RefreshHierarchy(selectionIds: group);
        if (!await SaveCurrentAsync()) throw new Exception("Group appearance fixture save");
        ResetHistory(); RefreshHierarchy(selectionIds: group);
        var baseline = _currentScene!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        SceneSpritePresentation Appearance(Guid id) => SceneSpritePresentation.Read(Entity(id)) ?? SceneSpritePresentation.Default;
        var unrelated = Entity(d);
        async Task WaitFor(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100; i++) { if (ready()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        async Task<GroupAppearanceWindow> Open()
        {
            GroupAppearanceButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => OwnedWindows.OfType<GroupAppearanceWindow>().Any(w => w.IsVisible), "Group appearance dialog unavailable");
            return OwnedWindows.OfType<GroupAppearanceWindow>().Single(w => w.IsVisible);
        }
        T Find<T>(GroupAppearanceWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Apply(GroupAppearanceWindow dialog)
        {
            var action = Find<Button>(dialog, "GroupAppearanceApply");
            await WaitFor(() => action.IsEnabled, "Group appearance apply disabled");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible && !_confirming, "Group appearance dialog did not finish");
        }
        async Task Reject(GroupAppearanceWindow dialog, ForgeSceneManifest unchanged)
        {
            var action = Find<Button>(dialog, "GroupAppearanceApply");
            await WaitFor(() => action.IsEnabled, "Group appearance apply unavailable");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "GroupAppearanceError").Text), "Invalid group appearance was not reported");
            if (!dialog.IsVisible || !ReferenceEquals(unchanged, _currentScene))
                throw new Exception("Invalid group appearance applied partially");
        }
        if (!GroupAppearanceButton.IsVisible || !GroupAppearanceMenu.IsEnabled) throw new Exception("Group appearance action unavailable");
        var dialog = await Open();
        var opacity = Find<TextBox>(dialog, "GroupAppearanceOpacity");
        var layer = Find<TextBox>(dialog, "GroupAppearanceRenderLayer");
        var mirrorY = Find<ComboBox>(dialog, "GroupAppearanceMirrorY");
        if (opacity.PlaceholderText != EditorLocalization.Get("GroupTransformMixed") ||
            Find<TextBox>(dialog, "GroupAppearanceParallaxX").PlaceholderText != EditorLocalization.Format("GroupTransformCurrent", "100") ||
            Find<Button>(dialog, "GroupAppearanceApply").IsEnabled)
            throw new Exception("Group appearance neutral/mixed/common values");
        opacity.Text = "70";
        layer.Text = "+=3/2";
        mirrorY.SelectedIndex = 2;
        await Reject(dialog, baseline);
        if (UndoMenu.IsEnabled) throw new Exception("Invalid group appearance added undo");
        layer.Text = "+=3";
        await Apply(dialog);
        var expectedA = originalA with { TintRgb = 0xCC4433, OpacityPercent = 70, RenderLayer = 4 };
        var expectedB = originalB with { OpacityPercent = 70, RenderLayer = 10, MirrorFlags = 2 };
        var expectedC = originalC with { TintRgb = 0x2233CC, OpacityPercent = 70, RenderLayer = 1, MirrorFlags = 3 };
        if (Appearance(a) != expectedA || Appearance(b) != expectedB || Appearance(c) != expectedC ||
            SceneMaterials.Read(Entity(a)) != red.Id || SceneMaterials.Read(Entity(b)).HasValue ||
            SceneMaterials.Read(Entity(c)) != blue.Id || Entity(d) != unrelated ||
            !SelectedIds().ToHashSet().SetEquals(group) || ids.Any(id => ForgeSceneTransform2D.Read(Entity(id)) != pose))
            throw new Exception("Group appearance partial fields, material links or unrelated transform");
        var first = _currentScene!;
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Group appearance first undo");
        MoveHistory(true);
        if (!ReferenceEquals(first, _currentScene)) throw new Exception("Group appearance first redo");
        dialog = await Open();
        var tint = Find<TextBox>(dialog, "GroupAppearanceTint");
        tint.Text = "#CC4433";
        await Reject(dialog, first);
        if (!Find<TextBlock>(dialog, "GroupAppearanceError").Text!.Contains(Entity(c).Name))
            throw new Exception("Group appearance material guard did not identify affected object");
        Find<CheckBox>(dialog, "GroupAppearanceDetach").IsChecked = true;
        await Apply(dialog);
        expectedB = expectedB with { TintRgb = 0xCC4433 };
        expectedC = expectedC with { TintRgb = 0xCC4433 };
        if (Appearance(a) != expectedA || Appearance(b) != expectedB || Appearance(c) != expectedC ||
            SceneMaterials.Read(Entity(a)) != red.Id || SceneMaterials.Read(Entity(c)).HasValue ||
            !_currentProject!.Materials.SequenceEqual(project.Materials))
            throw new Exception("Group appearance must detach only the changed linked object");
        var final = _currentScene!;
        MoveHistory(false);
        if (!ReferenceEquals(first, _currentScene) || SceneMaterials.Read(Entity(c)) != blue.Id) throw new Exception("Group appearance detach undo");
        MoveHistory(true);
        if (!ReferenceEquals(final, _currentScene) || SceneMaterials.Read(Entity(c)).HasValue) throw new Exception("Group appearance detach redo");
        dialog = await Open();
        Find<TextBox>(dialog, "GroupAppearanceTint").Text = "CC4433";
        await Apply(dialog);
        if (!ReferenceEquals(final, _currentScene)) throw new Exception("Group appearance no-op");
        MoveHistory(false);
        if (!ReferenceEquals(first, _currentScene)) throw new Exception("Group appearance no-op history");
        MoveHistory(true);
        dialog = await Open();
        Find<TextBox>(dialog, "GroupAppearanceOpacity").Text = "0";
        Find<Button>(dialog, "GroupAppearanceCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !dialog.IsVisible && !_confirming, "Group appearance cancel");
        if (!ReferenceEquals(final, _currentScene)) throw new Exception("Group appearance cancel changed scene");
        RefreshHierarchy(a); OnViewStateClick(LockButton, new RoutedEventArgs()); RefreshHierarchy(selectionIds: group);
        if (!GroupAppearanceButton.IsVisible || GroupAppearanceButton.IsEnabled || GroupAppearanceMenu.IsEnabled)
            throw new Exception("Group appearance lock");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!GroupAppearanceButton.IsEnabled || !await SaveCurrentAsync()) throw new Exception("Group appearance unlock/save");
        await ShowProjectAsync(project);
        if (Appearance(a) != expectedA || Appearance(b) != expectedB || Appearance(c) != expectedC ||
            Appearance(d) != originalD || SceneMaterials.Read(Entity(a)) != red.Id || SceneMaterials.Read(Entity(c)).HasValue ||
            GroupAppearanceButton.IsVisible || GroupAppearanceMenu.IsEnabled)
            throw new Exception("Group appearance save/reopen");

        // The separate group picker uses stable existing material IDs and never edits the library.
        ResetHistory(); RefreshHierarchy(selectionIds: group);
        var beforeMaterial = _currentScene!;
        unrelated = Entity(d);
        async Task<GroupMaterialsWindow> OpenMaterials()
        {
            GroupMaterialsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => OwnedWindows.OfType<GroupMaterialsWindow>().Any(w => w.IsVisible), "Group materials dialog unavailable");
            return OwnedWindows.OfType<GroupMaterialsWindow>().Single(w => w.IsVisible);
        }
        T FindMaterial<T>(GroupMaterialsWindow materialDialog, string name) where T : Control =>
            materialDialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task FinishMaterial(GroupMaterialsWindow materialDialog, string name)
        {
            var action = FindMaterial<Button>(materialDialog, name);
            await WaitFor(() => action.IsEnabled, "Material action disabled");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !materialDialog.IsVisible && !_confirming, "Material dialog did not finish");
        }
        if (!GroupMaterialsButton.IsVisible || !GroupMaterialsMenu.IsEnabled) throw new Exception("Group materials action unavailable");
        var chooser = await OpenMaterials();
        var list = FindMaterial<ListBox>(chooser, "GroupMaterialsList");
        if (list.SelectedItem is not null || FindMaterial<Button>(chooser, "GroupMaterialsAssign").IsEnabled)
            throw new Exception("Mixed materials must not imply a material choice");
        list.SelectedItem = list.Items.Cast<object>().Single(item => item.ToString() == blue.Name);
        await FinishMaterial(chooser, "GroupMaterialsAssign");
        var matchA = expectedA with { TintRgb = 0x2233CC, OpacityPercent = 70, BlendMode = 0 };
        var matchB = expectedB with { TintRgb = 0x2233CC, OpacityPercent = 70, BlendMode = 0 };
        var matchC = expectedC with { TintRgb = 0x2233CC, OpacityPercent = 70, BlendMode = 0 };
        if (Appearance(a) != matchA || Appearance(b) != matchB || Appearance(c) != matchC ||
            group.Any(id => SceneMaterials.Read(Entity(id)) != blue.Id) || Entity(d) != unrelated ||
            ids.Any(id => ForgeSceneTransform2D.Read(Entity(id)) != pose) ||
            !_currentProject!.Materials.SequenceEqual(project.Materials))
            throw new Exception("Group material assignment changed unrelated fields/library or wrong IDs");
        var assigned = _currentScene!;
        MoveHistory(false);
        if (!ReferenceEquals(beforeMaterial, _currentScene) || UndoMenu.IsEnabled ||
            SceneMaterials.Read(Entity(a)) != red.Id || SceneMaterials.Read(Entity(c)).HasValue)
            throw new Exception("Group material assignment undo");
        MoveHistory(true);
        if (!ReferenceEquals(assigned, _currentScene)) throw new Exception("Group material assignment redo");
        chooser = await OpenMaterials();
        if (FindMaterial<ListBox>(chooser, "GroupMaterialsList").SelectedItem?.ToString() != blue.Name)
            throw new Exception("Group materials common selection");
        await FinishMaterial(chooser, "GroupMaterialsAssign");
        if (!ReferenceEquals(assigned, _currentScene)) throw new Exception("Group material no-op");
        MoveHistory(false);
        if (!ReferenceEquals(beforeMaterial, _currentScene)) throw new Exception("Group material no-op history");
        MoveHistory(true);
        chooser = await OpenMaterials();
        await FinishMaterial(chooser, "GroupMaterialsDetach");
        var detached = _currentScene!;
        if (group.Any(id => SceneMaterials.Read(Entity(id)).HasValue) ||
            Appearance(a) != matchA || Appearance(b) != matchB || Appearance(c) != matchC)
            throw new Exception("Group material detach lost appearance");
        MoveHistory(false);
        if (!ReferenceEquals(assigned, _currentScene) || group.Any(id => SceneMaterials.Read(Entity(id)) != blue.Id))
            throw new Exception("Group material detach undo");
        MoveHistory(true);
        if (!ReferenceEquals(detached, _currentScene)) throw new Exception("Group material detach redo");
        chooser = await OpenMaterials();
        if (FindMaterial<Button>(chooser, "GroupMaterialsDetach").IsEnabled)
            throw new Exception("Group material detach must disable when no links remain");
        await FinishMaterial(chooser, "GroupMaterialsCancel");
        if (!ReferenceEquals(detached, _currentScene)) throw new Exception("Group material cancel");
        RefreshHierarchy(a); OnViewStateClick(LockButton, new RoutedEventArgs()); RefreshHierarchy(selectionIds: group);
        if (GroupMaterialsButton.IsEnabled || GroupMaterialsMenu.IsEnabled) throw new Exception("Group materials lock");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!await SaveCurrentAsync()) throw new Exception("Group materials save");
        await ShowProjectAsync(project);
        if (Appearance(a) != matchA || Appearance(b) != matchB || Appearance(c) != matchC ||
            group.Any(id => SceneMaterials.Read(Entity(id)).HasValue) ||
            !_currentProject!.Materials.SequenceEqual(project.Materials))
            throw new Exception("Group materials save and reopen");
    }

    /// <summary>Verify deliberate group runtime activation, state-aware commands, context tools and editor-only flags.</summary>
    private async Task VerifyGroupRuntimeStateAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Group game state");
        await ShowProjectAsync(project);
        var ids = new Guid[3];
        for (int i = 0; i < ids.Length; i++)
        {
            OnAddObjectClick(this, new RoutedEventArgs()); ids[i] = _selectedEntityId!.Value;
        }
        var a = ids[0]; var b = ids[1]; var d = ids[2]; var group = ids.Take(2).ToArray();
        var poseA = new ForgeTransform2D(-90, -40, 0, 1, 1);
        var poseB = new ForgeTransform2D(90, 40, 20, 1, 1);
        var appearance = SceneSpritePresentation.Default with { OpacityPercent = 65 };
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            e.Id == a ? ForgeSceneTransform2D.Write(appearance.Write(e), poseA) :
            e.Id == b ? ForgeSceneTransform2D.Write(e, poseB) with { Enabled = false } : e).ToArray() };
        RefreshHierarchy(selectionIds: group);
        if (!await SaveCurrentAsync()) throw new Exception("Group runtime fixture save");
        ResetHistory(); RefreshHierarchy(selectionIds: group);
        var baseline = _currentScene!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        var unrelated = Entity(d);
        _hiddenObjects.Add(b); RefreshHierarchy(selectionIds: group);
        if (!GroupRuntimePanel.IsVisible || !GroupEnableButton.IsEnabled || !GroupDisableButton.IsEnabled ||
            GroupRuntimeState.Text != EditorLocalization.Format("GroupRuntimeCount", 1, 1))
            throw new Exception("Mixed group runtime state");
        var popup = ShowLayerMenu(ScreenCenter(poseA));
        await Task.Delay(100);
        if (popup is null || !popup.IsOpen || !SelectedIds().ToHashSet().SetEquals(group) ||
            new[] { "GroupTransformTitle", "GroupPivotTitle", "GroupAppearanceTitle", "GroupMaterialsTitle", "GroupEnableTitle", "GroupDisableTitle" }
                .Any(key => !popup.Items.OfType<MenuItem>().Any(item => Equals(item.Header, EditorLocalization.Get(key)) && item.IsEnabled)))
            throw new Exception("Group context tools unavailable");
        popup.Close();
        GroupEnableButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var enabled = _currentScene!;
        if (!group.All(id => Entity(id).Enabled) || GroupEnableMenu.IsEnabled || !GroupDisableMenu.IsEnabled ||
            GroupRuntimeState.Text != EditorLocalization.Format("GroupRuntimeCount", 2, 0) || !_hiddenObjects.Contains(b) ||
            Entity(d) != unrelated || ForgeSceneTransform2D.Read(Entity(a)) != poseA || ForgeSceneTransform2D.Read(Entity(b)) != poseB ||
            SceneSpritePresentation.Read(Entity(a)) != appearance || !SelectedIds().ToHashSet().SetEquals(group))
            throw new Exception("Group enable touched editor flags, unrelated fields or selection");
        SetGroupRuntimeState(true);
        if (!ReferenceEquals(enabled, _currentScene)) throw new Exception("Group runtime no-op");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || Entity(b).Enabled)
            throw new Exception("Group runtime undo");
        MoveHistory(true);
        if (!ReferenceEquals(enabled, _currentScene)) throw new Exception("Group runtime redo");
        GroupDisableButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var disabled = _currentScene;
        if (group.Any(id => Entity(id).Enabled) || !GroupEnableButton.IsEnabled || GroupDisableButton.IsEnabled ||
            GroupRuntimeState.Text != EditorLocalization.Format("GroupRuntimeCount", 0, 2))
            throw new Exception("Group runtime disable");
        MoveHistory(false); MoveHistory(true);
        if (!ReferenceEquals(disabled, _currentScene)) throw new Exception("Group runtime disable history");
        RefreshHierarchy(a); OnViewStateClick(LockButton, new RoutedEventArgs()); RefreshHierarchy(selectionIds: group);
        if (GroupEnableButton.IsEnabled || GroupDisableButton.IsEnabled || GroupEnableMenu.IsEnabled || GroupDisableMenu.IsEnabled)
            throw new Exception("Group runtime lock");
        SetGroupRuntimeState(true);
        if (!ReferenceEquals(disabled, _currentScene)) throw new Exception("Locked group runtime write");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!GroupEnableButton.IsEnabled || !await SaveCurrentAsync()) throw new Exception("Group runtime unlock/save");
        await ShowProjectAsync(project);
        if (group.Any(id => Entity(id).Enabled) || !Entity(d).Enabled || GroupRuntimePanel.IsVisible ||
            GroupEnableMenu.IsEnabled || GroupDisableMenu.IsEnabled || SceneSpritePresentation.Read(Entity(a)) != appearance)
            throw new Exception("Group runtime save/reopen");
    }

    /// <summary>Verify group per-bit filtering, dynamic-body expressions, legacy shapes, atomic history and mixed component selection.</summary>
    private async Task VerifyGroupPhysicsAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Group physics tools");
        await ShowProjectAsync(project);
        var ids = new Guid[6];
        for (int i = 0; i < ids.Length; i++)
        {
            OnAddObjectClick(this, new RoutedEventArgs()); ids[i] = _selectedEntityId!.Value;
        }
        var a = ids[0]; var b = ids[1]; var c = ids[2]; var d = ids[3]; var e = ids[4]; var f = ids[5];
        var group = ids.Take(5).ToArray();
        var boxA = new SceneBox2D(38, 21, new string('1', 256), OffsetX: 3, OffsetY: -2,
            Layer: 2, CollidesWith: 1, Dynamic: true, Density: 1.5, Friction: 0.4,
            Bounce: 0.1, Gravity: 0.5, LinearDamping: 2, InitialVelocityX: 10, InitialAngularVelocity: 1.25);
        var boxB = new SceneBox2D(24, 30, Layer: 3, CollidesWith: 2, Dynamic: true, Density: 600,
            Friction: 0.8, Bounce: 0.3, Gravity: -1, FixedRotation: true);
        var boxC = new SceneBox2D(40, 20, OffsetX: -4, Layer: 5, CollidesWith: 8,
            IsTrigger: true, TriggerAction: 4, TriggerAmount: 37);
        var boxD = new SceneBox2D(14, 17);
        var boxF = new SceneBox2D(77, 42, Layer: 7, CollidesWith: 32, OneWay: true);
        var appearance = SceneSpritePresentation.Default with { OpacityPercent = 65, RenderLayer = 3 };
        var pose = new ForgeTransform2D(1.23456789, -4.98765432, 0, 1.5, 0.75);
        SceneBox2D? Shape(Guid id) => id == a ? boxA : id == b ? boxB : id == c ? boxC : id == d ? boxD : id == f ? boxF : null;
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(entity =>
            ForgeSceneTransform2D.Write(SceneBox2D.Write(entity.Id == a ? appearance.Write(entity) : entity, Shape(entity.Id)), pose)).ToArray() };
        RefreshHierarchy(selectionIds: group);
        if (!await SaveCurrentAsync()) throw new Exception("Group physics fixture save");
        ResetHistory(); RefreshHierarchy(selectionIds: group);
        var baseline = _currentScene!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(item => item.Id == id);
        SceneBox2D? Box(Guid id) => SceneBox2D.Read(Entity(id));
        ForgeSceneComponent Component(Guid id) => Entity(id).Components.Single(item => item.TypeId == SceneBox2D.TypeId);
        var missing = Entity(e); var unrelated = Entity(f); var triggerComponent = Component(c);
        if (Component(d).SchemaVersion != 1) throw new Exception("Legacy fixture");
        async Task WaitFor(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100; i++) { if (ready()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        async Task<GroupPhysicsWindow> Open()
        {
            GroupPhysicsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => OwnedWindows.OfType<GroupPhysicsWindow>().Any(w => w.IsVisible), "Group physics dialog unavailable");
            return OwnedWindows.OfType<GroupPhysicsWindow>().Single(w => w.IsVisible);
        }
        T Find<T>(GroupPhysicsWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Apply(GroupPhysicsWindow dialog)
        {
            var action = Find<Button>(dialog, "GroupPhysicsApply");
            await WaitFor(() => action.IsEnabled, "Group physics apply disabled");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible && !_confirming, "Group physics dialog did not finish");
        }
        if (!GroupPhysicsButton.IsEnabled || !GroupPhysicsMenu.IsEnabled) throw new Exception("Group physics action unavailable");
        var dialog = await Open();
        var density = Find<TextBox>(dialog, "GroupPhysicsDensity");
        var apply = Find<Button>(dialog, "GroupPhysicsApply");
        var layer = Find<ComboBox>(dialog, "GroupPhysicsLayer");
        var bit1 = Find<ComboBox>(dialog, "GroupPhysicsFilter1");
        var bit3 = Find<ComboBox>(dialog, "GroupPhysicsFilter3");
        if (Find<TextBlock>(dialog, "GroupPhysicsCount").Text != EditorLocalization.Format("GroupPhysicsCount", 5, 4, 2) ||
            density.PlaceholderText != EditorLocalization.Get("GroupTransformMixed") || apply.IsEnabled ||
            bit1.SelectedIndex != 0 || layer.SelectedIndex != 0)
            throw new Exception("Group physics neutral/mixed/count");
        Find<Button>(dialog, "GroupPhysicsAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Enumerable.Range(1, 8).Any(i => Find<ComboBox>(dialog, "GroupPhysicsFilter" + i).SelectedIndex != 2))
            throw new Exception("Group physics all mask preset");
        Find<Button>(dialog, "GroupPhysicsNone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Enumerable.Range(1, 8).Any(i => Find<ComboBox>(dialog, "GroupPhysicsFilter" + i).SelectedIndex != 1))
            throw new Exception("Group physics empty mask preset");
        Find<Button>(dialog, "GroupPhysicsKeep").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Enumerable.Range(1, 8).Any(i => Find<ComboBox>(dialog, "GroupPhysicsFilter" + i).SelectedIndex != 0))
            throw new Exception("Group physics keep mask preset");
        layer.SelectedIndex = 4;
        bit1.SelectedIndex = 1; bit3.SelectedIndex = 2;
        density.Text = "*=2"; // B exceeds 1000, so no filter or body edits may be applied.
        Find<TextBox>(dialog, "GroupPhysicsFriction").Text = "1/5";
        Find<TextBox>(dialog, "GroupPhysicsLinearDamping").Text = "+=1";
        await WaitFor(() => apply.IsEnabled, "Group physics pending apply");
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "GroupPhysicsError").Text), "Group physics rejection missing");
        if (!ReferenceEquals(baseline, _currentScene) || !dialog.IsVisible || UndoMenu.IsEnabled)
            throw new Exception("Invalid body field applied a partial collision edit");
        density.Text = "+=0,5";
        await Apply(dialog);
        var expectedA = boxA with { Layer = 4, CollidesWith = 4, Density = 2, Friction = 0.2, LinearDamping = 3 };
        var expectedB = boxB with { Layer = 4, CollidesWith = 6, Density = 600.5, Friction = 0.2, LinearDamping = 1 };
        var expectedC = boxC with { Layer = 4, CollidesWith = 12 };
        var expectedD = boxD with { Layer = 4, CollidesWith = 254 };
        if (Box(a) != expectedA || Box(b) != expectedB || Box(c) != expectedC || Box(d) != expectedD ||
            Box(e).HasValue || Entity(e) != missing || Entity(f) != unrelated ||
            SceneSpritePresentation.Read(Entity(a)) != appearance || ids.Any(id => ForgeSceneTransform2D.Read(Entity(id)) != pose) ||
            !SelectedIds().ToHashSet().SetEquals(group) || Component(c).SchemaVersion != triggerComponent.SchemaVersion ||
            triggerComponent.Data.Where(pair => pair.Key is not ("layer" or "collides_with"))
                .Any(pair => !Equals(pair.Value, Component(c).Data[pair.Key])) ||
            Component(d).SchemaVersion != 2)
            throw new Exception("Group physics filter/dynamic values, legacy upgrade, shape, trigger or untouched object");
        var changed = _currentScene!;
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || Box(a) != boxA || Component(d).SchemaVersion != 1)
            throw new Exception("Group physics atomic undo");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group physics redo");
        dialog = await Open(); Find<ComboBox>(dialog, "GroupPhysicsLayer").SelectedIndex = 4;
        await Apply(dialog);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group physics no-op");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Group physics no-op history");
        MoveHistory(true);
        dialog = await Open();
        Find<ComboBox>(dialog, "GroupPhysicsLayer").SelectedIndex = 8;
        Find<Button>(dialog, "GroupPhysicsCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !dialog.IsVisible && !_confirming, "Group physics cancel");
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group physics cancel changed scene");
        RefreshHierarchy(selectionIds: [c, d, e]);
        dialog = await Open();
        if (Find<TextBox>(dialog, "GroupPhysicsDensity").IsEnabled ||
            Find<TextBlock>(dialog, "GroupPhysicsCount").Text != EditorLocalization.Format("GroupPhysicsCount", 3, 2, 0))
            throw new Exception("Static/trigger group must not expose dynamic fields");
        Find<Button>(dialog, "GroupPhysicsCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !dialog.IsVisible && !_confirming, "Static group physics cancel");
        RefreshHierarchy(e); OnViewStateClick(LockButton, new RoutedEventArgs()); RefreshHierarchy(selectionIds: group);
        if (GroupPhysicsButton.IsEnabled || GroupPhysicsMenu.IsEnabled) throw new Exception("Group physics must respect any locked member");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!GroupPhysicsButton.IsEnabled || !await SaveCurrentAsync()) throw new Exception("Group physics unlock/save");
        await ShowProjectAsync(project);
        if (Box(a) != expectedA || Box(b) != expectedB || Box(c) != expectedC || Box(d) != expectedD ||
            Box(e).HasValue || Box(f) != boxF || GroupPhysicsButton.IsVisible || GroupPhysicsMenu.IsEnabled)
            throw new Exception("Group physics save and reopen");
    }

    /// <summary>Exercise pinned UUID scope, independent edits, live comparison, deletion/undo, locks and scene switching.</summary>
    private async Task VerifyPinnedInspectorAsync(DirectoryInfo root)
    {
        var material = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Pinned material", Tint = "#123456", Opacity = 70 };
        var project = (await _projectService.CreateAsync(root.FullName, "Pinned inspector")) with { Materials = [material] };
        await _projectService.SaveAsync(project); await ShowProjectAsync(project);
        OnAddObjectClick(this, new RoutedEventArgs()); var a = _selectedEntityId!.Value;
        OnAddObjectClick(this, new RoutedEventArgs()); var b = _selectedEntityId!.Value;
        var poseA = new ForgeTransform2D(12.3456789, -9.87654321, 17.25, 1.25, 0.75);
        var poseB = new ForgeTransform2D(-90, 40, -30, 2, 1);
        var box = new SceneBox2D(46, 22, Layer: 3, CollidesWith: 5);
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            e.Id == a ? SceneBox2D.Write(SceneMaterials.Assign(ForgeSceneTransform2D.Write(e, poseA), material), box) with { Name = "Pinned A" } :
            ForgeSceneTransform2D.Write(e, poseB) with { Name = "Selected B" }).ToArray() };
        RefreshHierarchy(a);
        if (!await SaveCurrentAsync()) throw new Exception("Pinned fixture save");
        ResetHistory(); RefreshHierarchy(a);
        var baseline = _currentScene!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        ForgeTransform2D Pose(Guid id) => ForgeSceneTransform2D.Read(Entity(id));
        if (!PinCurrentInspectorButton.IsEnabled || PinnedInspectorPanel.IsVisible) throw new Exception("Pinned inspector initial state");
        PinCurrentInspectorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!PinnedInspectorPanel.IsVisible || PinCurrentInspectorButton.IsEnabled || PinnedInspectorId.Text != a.ToString("D") ||
            PinnedInspectorName.Text != "Pinned A" || !PinnedInspectorDetails.Text!.Contains("12.3456789") ||
            !PinnedInspectorDetails.Text.Contains(material.Name) || !PinnedInspectorDetails.Text.Contains("00000101") ||
            !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Pinned overview UUID, authored data or history");
        string pinnedBefore = PinnedInspectorDetails.Text!;
        RefreshHierarchy(b);
        if (_selectedEntityId != b || SelectedObjectNameInput.Text != "Selected B" || PinnedInspectorId.Text != a.ToString("D") ||
            PinnedInspectorDetails.Text != pinnedBefore || !PinCurrentInspectorButton.IsEnabled || !EditPinnedInspectorMenu.IsEnabled)
            throw new Exception("Pinned overview must coexist with ordinary inspector");
        async Task WaitFor(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100; i++) { if (ready()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        async Task<GroupTransformWindow> Open()
        {
            EditPinnedInspectorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => OwnedWindows.OfType<GroupTransformWindow>().Any(w => w.IsVisible), "Pinned transform dialog unavailable");
            return OwnedWindows.OfType<GroupTransformWindow>().Single(w => w.IsVisible);
        }
        T Find<T>(GroupTransformWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Apply(GroupTransformWindow dialog)
        {
            var action = Find<Button>(dialog, "GroupTransformApply");
            await WaitFor(() => action.IsEnabled, "Pinned transform apply disabled");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible && !_confirming, "Pinned transform dialog did not finish");
        }
        var dialog = await Open();
        var input = Find<TextBox>(dialog, "GroupTransformPositionX");
        if (dialog.Title != EditorLocalization.Get("PinnedTransformTitle") ||
            !input.PlaceholderText!.Contains("12.3456789"))
            throw new Exception("Pinned transform dialog is not for the pin");
        input.Text = "+=20/2";
        Find<TextBox>(dialog, "GroupTransformScaleY").Text = "0";
        var apply = Find<Button>(dialog, "GroupTransformApply");
        await WaitFor(() => apply.IsEnabled, "Pinned invalid apply disabled");
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "GroupTransformError").Text), "Pinned invalid transform accepted");
        if (!ReferenceEquals(baseline, _currentScene) || !dialog.IsVisible || UndoMenu.IsEnabled)
            throw new Exception("Pinned invalid transform changed scene");
        Find<TextBox>(dialog, "GroupTransformScaleY").Text = "";
        await Apply(dialog);
        var expected = poseA with { PositionX = poseA.PositionX + 10 };
        var changed = _currentScene!;
        if (Pose(a) != expected || Pose(b) != poseB || _selectedEntityId != b || SceneBox2D.Read(Entity(a)) != box ||
            SceneMaterials.Read(Entity(a)) != material.Id || PinnedInspectorId.Text != a.ToString("D") ||
            PinnedInspectorDetails.Text == pinnedBefore || SelectedObjectNameInput.Text != "Selected B")
            throw new Exception("Independent pinned transform, summary or ordinary target");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || PinnedInspectorDetails.Text != pinnedBefore || UndoMenu.IsEnabled)
            throw new Exception("Pinned undo");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Pinned redo");
        dialog = await Open();
        Find<TextBox>(dialog, "GroupTransformPositionX").Text = "+=0";
        await Apply(dialog);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Pinned no-op");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Pinned no-op history");
        MoveHistory(true);
        RefreshHierarchy(a); OnViewStateClick(LockButton, new RoutedEventArgs()); RefreshHierarchy(b);
        if (EditPinnedInspectorButton.IsEnabled || EditPinnedInspectorMenu.IsEnabled || !FindPinnedInspectorButton.IsEnabled)
            throw new Exception("Pinned transform ignores pinned object's lock");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!EditPinnedInspectorButton.IsEnabled) throw new Exception("Pinned unlock");
        // A changed pin during the modal operation must never write the former target.
        dialog = await Open(); Find<TextBox>(dialog, "GroupTransformPositionY").Text = "100";
        ClearPinnedInspector();
        await Apply(dialog);
        if (!ReferenceEquals(changed, _currentScene) || PinnedInspectorPanel.IsVisible)
            throw new Exception("Stale pinned dialog wrote scene");
        RefreshHierarchy(a); PinCurrentInspectorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RefreshHierarchy(b);
        FindPinnedInspectorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_selectedEntityId != a || PinnedInspectorId.Text != a.ToString("D"))
            throw new Exception("Find pinned UUID");
        SelectedObjectNameInput.Text = "Pinned A renamed";
        OnApplyObjectNameClick(this, new RoutedEventArgs());
        RefreshHierarchy(b);
        if (PinnedInspectorName.Text != "Pinned A renamed" || SelectedObjectNameInput.Text != "Selected B")
            throw new Exception("Live pinned rename");
        EditorLocalization.Apply("en"); RenderScene();
        if (!PinnedInspectorDetails.Text!.Contains("Game state:") || PinnedInspectorName.Text != "Pinned A renamed")
            throw new Exception("Pinned language refresh");
        EditorLocalization.Apply("ru"); RenderScene();
        var beforeDelete = _currentScene;
        RefreshHierarchy(a); OnDeleteObjectClick(this, new RoutedEventArgs());
        if (!PinnedInspectorPanel.IsVisible || PinnedInspectorDetails.Text != EditorLocalization.Get("PinnedInspectorMissing") ||
            FindPinnedInspectorButton.IsEnabled || EditPinnedInspectorButton.IsEnabled || PinnedInspectorId.Text != a.ToString("D"))
            throw new Exception("Missing pin must not rebind");
        MoveHistory(false);
        if (!ReferenceEquals(beforeDelete, _currentScene) || PinnedInspectorName.Text != "Pinned A renamed" ||
            !FindPinnedInspectorButton.IsEnabled || Pose(a) != expected)
            throw new Exception("Deleted pin did not recover after undo");
        RefreshHierarchy(selectionIds: [a, b]);
        if (PinCurrentInspectorButton.IsEnabled || !PinnedInspectorPanel.IsVisible)
            throw new Exception("Group selection replaced the pin");
        RefreshHierarchy(b); ClearPinnedInspectorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (PinnedInspectorPanel.IsVisible || _selectedEntityId != b || !ReferenceEquals(beforeDelete, _currentScene))
            throw new Exception("Unpin changed selection or scene");
        PinCurrentInspectorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!await SaveCurrentAsync()) throw new Exception("Pinned save fixture");
        if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, "Pinned scope")))
            throw new Exception("Pinned scene switch");
        if (PinnedInspectorPanel.IsVisible || EditPinnedInspectorMenu.IsEnabled || _inspectorPin is not null)
            throw new Exception("Pinned inspector leaked into another scene");
    }

    /// <summary>Navigate exact single/group UUID selections independently of document undo and camera state.</summary>
    private async Task VerifySelectionNavigationAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Selection navigation");
        await ShowProjectAsync(project);
        OnAddObjectClick(this, new RoutedEventArgs()); var a = _selectedEntityId!.Value;
        OnAddObjectClick(this, new RoutedEventArgs()); var b = _selectedEntityId!.Value;
        OnAddObjectClick(this, new RoutedEventArgs()); var c = _selectedEntityId!.Value;
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            e with { Name = e.Id == a ? "Alpha" : e.Id == b ? "Beta" : "Gamma" }).ToArray() };
        RefreshHierarchy();
        if (!await SaveCurrentAsync()) throw new Exception("Selection navigation save");
        ResetHistory(); RefreshHierarchy();
        var baseline = _currentScene;
        var zoom = _cameraZoom; var offset = _cameraOffset;
        void IsSelection(params Guid[] ids)
        {
            if (!SelectedIds().Order().SequenceEqual(ids.Order())) throw new Exception("Selection navigation UUID mismatch");
        }
        void Back() => PreviousSelectionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Forward() => NextSelectionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (PreviousSelectionMenu.IsEnabled || NextSelectionMenu.IsEnabled) throw new Exception("Empty selection history");
        RefreshHierarchy(a); RefreshHierarchy(b); RefreshHierarchy(selectionIds: [a,c]);
        var count = _selectionNavigation.Count;
        RefreshHierarchy(selectionIds: [c,a]);
        if (_selectionNavigation.Count != count || NextSelectionMenu.IsEnabled || !PreviousSelectionMenu.IsEnabled)
            throw new Exception("Duplicate selection recorded or direction not available");
        Back(); IsSelection(b);
        Back(); IsSelection(a);
        Back(); IsSelection();
        if (PreviousSelectionMenu.IsEnabled) throw new Exception("History escaped lower boundary");
        Forward(); IsSelection(a);
        Forward(); IsSelection(b);
        Forward(); IsSelection(a,c);
        if (NextSelectionMenu.IsEnabled || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled ||
            _cameraZoom != zoom || _cameraOffset != offset)
            throw new Exception("Navigation changed document/history/camera");
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt });
        IsSelection(b);
        InspectorSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt });
        IsSelection(b);
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Right, KeyModifiers = KeyModifiers.Alt });
        IsSelection(a,c);
        var shortcutDialog = BuildWorkspaceShortcutsDialog();
        shortcutDialog.Show(); await Task.Delay(50);
        ComboBox ChordBox(string name) => shortcutDialog.GetLogicalDescendants().OfType<ComboBox>().Single(x => x.Name == name);
        Button ShortcutApply() => shortcutDialog.GetLogicalDescendants().OfType<Button>().Single(x => x.Name == "ShortcutApply");
        void Chord(string box, string chord)
        {
            var control = ChordBox(box);
            control.SelectedItem = control.Items.OfType<ShortcutChoice>().Single(x => x.Chord == chord);
        }
        Chord("ShortcutPreviousSelection", "Alt+Right");
        if (ShortcutApply().IsEnabled) throw new Exception("Selection shortcut conflict accepted");
        Chord("ShortcutPreviousSelection", "F3");
        Chord("ShortcutNextSelection", "");
        Chord("ShortcutFocusScene", "Alt+Left");
        ShortcutApply().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt });
        IsSelection(a,c);
        if (!_focusScene) throw new Exception("Alt chord reassigned to workspace focus did not work");
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt });
        if (_focusScene) throw new Exception("Reassigned Alt chord did not restore workspace");
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F3 });
        IsSelection(b);
        RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Right, KeyModifiers = KeyModifiers.Alt });
        IsSelection(b);
        if (!PreviousSelectionMenu.Header!.ToString()!.Contains("F3") || NextSelectionMenu.Header!.ToString()!.Contains("Alt+Right"))
            throw new Exception("Selection shortcut labels");
        _workspaceShortcuts.TryApply(new()); RefreshWorkspaceShortcutLabels();
        _confirming = true; NavigateSelection(-1); _confirming = false; IsSelection(b);
        RefreshHierarchy(c); IsSelection(c);
        if (NextSelectionMenu.IsEnabled) throw new Exception("New selection must branch forward history");
        SceneHierarchySearch.Text = "Gamma";
        await Task.Delay(50);
        Back(); IsSelection(b);
        if (!string.IsNullOrEmpty(SceneHierarchySearch.Text)) throw new Exception("Navigation did not reveal filtered target");
        // Removal leaves old UUID states in history, but traversal skips missing objects and groups.
        RefreshHierarchy(c); RefreshHierarchy(selectionIds: [a,c]); RefreshHierarchy(b);
        RememberScene();
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Where(e => e.Id != c).ToArray() };
        RefreshHierarchy(b);
        Back(); IsSelection(a);
        if (!UndoMenu.IsEnabled || RedoMenu.IsEnabled || _currentScene.Entities.Any(e => e.Id == c))
            throw new Exception("Navigation used document undo or restored a deleted object");
        MoveHistory(false); IsSelection(b);
        if (!ReferenceEquals(baseline, _currentScene) || !RedoMenu.IsEnabled) throw new Exception("Document undo independent");
        Back(); IsSelection(a);
        if (!RedoMenu.IsEnabled) throw new Exception("Scene redo lost during navigation");
        ClearSelectionNavigation(); RefreshHierarchy(a);
        for (int i = 0; i < SelectionNavigationCapacity + 10; i++) RefreshHierarchy(i % 2 == 0 ? b : a);
        if (_selectionNavigation.Count != SelectionNavigationCapacity ||
            _selectionNavigationIndex != SelectionNavigationCapacity - 1) throw new Exception("Unbounded selection history");
        if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, "New selection scope")))
            throw new Exception("Selection navigation scene switch");
        if (PreviousSelectionMenu.IsEnabled || NextSelectionMenu.IsEnabled || _selectionNavigation.Count > 1)
            throw new Exception("History leaked across scenes");
    }

    /// <summary>Verify linked insertion, three-way group refresh, local overrides, persistence, source resolution and detach.</summary>
    private async Task VerifyLinkedPrefabAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Linked templates");
        await ShowProjectAsync(project);
        var sourcePose = new ForgeTransform2D(15, 20, 0, 1, 1);
        var sourceBox = new SceneBox2D(42, 24, Layer: 2, CollidesWith: 7);
        var sourceVisual = SceneSpritePresentation.Default with { TintRgb = 0x112233, OpacityPercent = 80 };
        var sourceDecor = new SceneDecorBehaviour("rotate", 20, 0);
        var source = sourceDecor.Write(sourceVisual.Write(SceneBox2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Template object" }, sourcePose), sourceBox)));
        string file = await _projectService.CreatePrefabAsync(project, "Linked source", source);
        string folder = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs");
        string path = Path.Combine(folder, file);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };
        var original = JsonSerializer.Deserialize<ForgePrefabManifest>(await File.ReadAllTextAsync(path), options)!;
        var copy = await _projectService.InstantiatePrefabAsync(project, file);
        if (copy.PrefabInstance != null || copy.Id == original.Root.Id) throw new Exception("Old copy workflow changed");
        RefreshPrefabs(file);
        if (!InsertLinkedPrefabButton.IsEnabled || !await InsertPrefabAsync(true)) throw new Exception("Linked insertion");
        var a = _selectedEntityId!.Value;
        if (!await InsertPrefabAsync(true)) throw new Exception("Second linked insertion");
        var b = _selectedEntityId!.Value;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        if (a == b || a == original.Root.Id || b == original.Root.Id ||
            Entity(a).PrefabInstance?.PrefabId != original.PrefabId || Entity(b).PrefabInstance?.PrefabId != original.PrefabId ||
            !LinkedPrefabPanel.IsVisible || LinkedPrefabId.Text != original.PrefabId.ToString("D") ||
            PrefabInstanceRules.CountOverrides(Entity(b)) != 0)
            throw new Exception("Linked identities/baseline/inspector");
        MoveHistory(false);
        if (_currentScene!.Entities.Any(e => e.Id == b) || !File.Exists(path)) throw new Exception("Linked insertion undo");
        MoveHistory(true);
        if (Entity(b).PrefabInstance?.PrefabId != original.PrefabId) throw new Exception("Linked insertion redo");

        var localPose = new ForgeTransform2D(125.125, -55.5, 17, 1.25, 0.8);
        var localVisual = sourceVisual with { TintRgb = 0xAABBCC, OpacityPercent = 35 };
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            e.Id == b ? SceneDecorBehaviour.Remove(localVisual.Write(ForgeSceneTransform2D.Write(e, localPose))) with
                { Name = "Local B", Enabled = false } : e).ToArray() };
        RefreshHierarchy(b);
        if (PrefabInstanceRules.CountOverrides(Entity(b)) != 2 || !LinkedPrefabOverrideStatus.Text!.Contains("2"))
            throw new Exception("Local group overrides not reported");
        if (!await SaveCurrentAsync()) throw new Exception("Linked initial save");
        ResetHistory(); RefreshHierarchy(b);
        var beforeSource = _currentScene;
        // Reorder only source JSON properties/components, preserving the identical values.
        var reordered = original with { Root = original.Root with { Components = original.Root.Components.Reverse()
            .Select(c => c with { Data = c.Data.Reverse().ToDictionary(x => x.Key, x => x.Value) }).ToArray() } };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(reordered, options));
        if (!await RefreshLinkedPrefabAsync() || !ReferenceEquals(beforeSource, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Canonical digest treated property order as a change");
        var latestVisual = sourceVisual with { TintRgb = 0x00FFAA, OpacityPercent = 65 };
        var latestBox = sourceBox with { Width = 84, Layer = 4 };
        var light = new PointLight2D(190, 75, 0x123456, 25);
        var latestDecor = sourceDecor with { Rate = 50 };
        var latestRoot = SceneLighting2D.Write(latestDecor.Write(latestVisual.Write(SceneBox2D.Write(
            ForgeSceneTransform2D.Write(original.Root, sourcePose with { PositionX = 900 }), latestBox))), light)
            with { Name = "Source renamed", Enabled = false };
        var latest = original with { Name = "Updated source", Root = latestRoot };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(latest, options));
        string renamed = Path.Combine(folder, "Renamed template.forgePrefab");
        File.Move(path, renamed); path = renamed;
        // UUID resolution deliberately refuses duplicates rather than selecting a filename.
        string duplicate = Path.Combine(folder, "Duplicate.forgePrefab");
        File.Copy(path, duplicate);
        if (await RefreshLinkedPrefabAsync() || !ReferenceEquals(beforeSource, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Duplicate source changed linked object");
        File.Delete(duplicate);
        OnViewStateClick(LockButton, new RoutedEventArgs());
        if (RefreshLinkedPrefabButton.IsEnabled || DetachLinkedPrefabButton.IsEnabled ||
            await RefreshLinkedPrefabAsync()) throw new Exception("Linked refresh ignores editor lock");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!await RefreshLinkedPrefabAsync()) throw new Exception("Linked refresh after source rename");
        var updatedB = _currentScene;
        if (Entity(b).Name != "Local B" || Entity(b).Enabled || ForgeSceneTransform2D.Read(Entity(b)) != localPose ||
            SceneSpritePresentation.Read(Entity(b)) != localVisual || SceneDecorBehaviour.Read(Entity(b)) != null ||
            SceneBox2D.Read(Entity(b)) != latestBox || SceneLighting2D.Read(Entity(b)) != light ||
            PrefabInstanceRules.CountOverrides(Entity(b)) != 2 || _selectedEntityId != b ||
            SceneBox2D.Read(Entity(a)) != sourceBox)
            throw new Exception("Refresh did not preserve local groups and update inherited groups atomically");
        MoveHistory(false);
        if (!ReferenceEquals(beforeSource, _currentScene) || SceneLighting2D.Read(Entity(b)) != null || UndoMenu.IsEnabled)
            throw new Exception("Linked refresh undo");
        MoveHistory(true);
        if (!ReferenceEquals(updatedB, _currentScene)) throw new Exception("Linked refresh redo");
        if (!await RefreshLinkedPrefabAsync() || !ReferenceEquals(updatedB, _currentScene))
            throw new Exception("Identical linked refresh changed document");
        RefreshHierarchy(a);
        if (!await RefreshLinkedPrefabAsync() || SceneSpritePresentation.Read(Entity(a)) != latestVisual ||
            SceneDecorBehaviour.Read(Entity(a)) != latestDecor || SceneBox2D.Read(Entity(a)) != latestBox ||
            ForgeSceneTransform2D.Read(Entity(a)) != sourcePose || Entity(a).Name != source.Name || !Entity(a).Enabled)
            throw new Exception("Unmodified groups did not inherit changed source");
        latest = latest with { Root = SceneDecorBehaviour.Remove(SceneLighting2D.Write(latest.Root, null)) };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(latest, options));
        if (!await RefreshLinkedPrefabAsync() || SceneDecorBehaviour.Read(Entity(a)) != null ||
            SceneLighting2D.Read(Entity(a)) != null || PrefabInstanceRules.CountOverrides(Entity(a)) != 0)
            throw new Exception("Inherited group removal");
        RefreshHierarchy(b);
        if (!await RefreshLinkedPrefabAsync() || SceneLighting2D.Read(Entity(b)) != null ||
            PrefabInstanceRules.CountOverrides(Entity(b)) != 1)
            throw new Exception("Override converging to latest source");
        // Source removal is non-destructive: materialized components persist and can still be detached.
        string absent = path + ".bak"; File.Move(path, absent);
        var beforeMissing = _currentScene;
        if (await RefreshLinkedPrefabAsync() || !ReferenceEquals(beforeMissing, _currentScene))
            throw new Exception("Missing source wrote scene");
        if (!await SaveCurrentAsync()) throw new Exception("Save linked scene without source");
        await ShowProjectAsync(project);
        RefreshHierarchy(b);
        if (Entity(b).PrefabInstance?.PrefabId != original.PrefabId || Entity(b).Name != "Local B" ||
            ForgeSceneTransform2D.Read(Entity(b)) != localPose || SceneSpritePresentation.Read(Entity(b)) != localVisual ||
            SceneBox2D.Read(Entity(b)) != latestBox || PrefabInstanceRules.CountOverrides(Entity(b)) != 1)
            throw new Exception("Linked snapshot persistence");
        var saved = _currentScene;
        DetachLinkedPrefabButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (Entity(b).PrefabInstance != null || LinkedPrefabPanel.IsVisible || SceneBox2D.Read(Entity(b)) != latestBox ||
            Entity(a).PrefabInstance?.PrefabId != original.PrefabId || ForgeSceneTransform2D.Read(Entity(b)) != localPose)
            throw new Exception("Detach changed materialized data");
        MoveHistory(false);
        if (!ReferenceEquals(saved, _currentScene) || !LinkedPrefabPanel.IsVisible) throw new Exception("Undo detach");
        MoveHistory(true);
        if (Entity(b).PrefabInstance != null) throw new Exception("Redo detach");

        // A linked object's snapshot can be used as a new independent source, without a nested link.
        string independent = await _projectService.CreatePrefabAsync(project, "Independent snapshot", Entity(a));
        if ((await _projectService.InstantiatePrefabAsync(project, independent)).PrefabInstance != null)
            throw new Exception("Linked source copied nested metadata");
        // Reject malformed metadata in the scene contract, rather than silently discarding it.
        var invalid = Entity(a) with { PrefabInstance = Entity(a).PrefabInstance! with { Baseline = new() } };
        try { ProjectService.ValidateLinkedPrefabScene([invalid]); throw new Exception("Invalid linked metadata accepted"); }
        catch (InvalidDataException) { }
    }

    /// <summary>Verify the actual replacement confirmation, stale revisions, identity preservation and backup bytes.</summary>
    private async Task VerifyPrefabSourceReplacementAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Replace template source");
        await ShowProjectAsync(project);
        var pose = new ForgeTransform2D(15, 20, 0, 1, 1);
        var box = new SceneBox2D(42, 24, Layer: 2, CollidesWith: 7);
        var visual = SceneSpritePresentation.Default with { TintRgb = 0x112233, OpacityPercent = 80 };
        var source = visual.Write(SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Before source" }, pose), box));
        string file = await _projectService.CreatePrefabAsync(project, "Source asset", source);
        string folder = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs");
        string path = Path.Combine(folder, file);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };
        byte[] before = await File.ReadAllBytesAsync(path);
        var original = JsonSerializer.Deserialize<ForgePrefabManifest>(before, options)!;
        string[] Backups() => Directory.GetFiles(folder, "*.bak");
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        RefreshPrefabs(file);
        if (!await InsertPrefabAsync()) throw new Exception("Independent insert failed");
        Guid independent = _selectedEntityId!.Value;
        if (!ReplacePrefabSourceButton.IsEnabled) throw new Exception("Replacement button not enabled after independent insertion");
        var noOp = await _projectService.PreparePrefabReplacementAsync(project, file, Entity(independent));
        if (noOp.Changed) throw new Exception("Identical source plan changed: " + JsonSerializer.Serialize(noOp.After, options));
        if (!await ReplacePrefabSourceAsync() || !(await File.ReadAllBytesAsync(path)).SequenceEqual(before) || Backups().Length != 0)
            throw new Exception("Identical source replacement was not a no-op");
        OnViewStateClick(LockButton, new RoutedEventArgs());
        if (ReplacePrefabSourceButton.IsEnabled || await ReplacePrefabSourceAsync()) throw new Exception("Locked source target accepted");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!await InsertPrefabAsync(true)) throw new Exception("Linked insert failed");
        Guid linked = _selectedEntityId!.Value;
        if (ReplacePrefabSourceButton.IsEnabled || await ReplacePrefabSourceAsync()) throw new Exception("Linked replacement target accepted");

        var nextPose = new ForgeTransform2D(90.125, -23.5, 28, 1.5, 0.75);
        var nextBox = box with { Width = 84, Layer = 4 };
        var nextVisual = visual with { TintRgb = 0xAA8844, OpacityPercent = 35 };
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            e.Id == independent ? nextVisual.Write(SceneBox2D.Write(ForgeSceneTransform2D.Write(e, nextPose), nextBox))
                with { Name = "After source", Enabled = false } : e).ToArray() };
        RefreshHierarchy(independent);
        if (!await SaveCurrentAsync()) throw new Exception("Replacement fixture save");
        ResetHistory(); RefreshHierarchy(independent); RefreshPrefabs(file);
        var scene = _currentScene;
        async Task<PrefabSourceReplaceWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<PrefabSourceReplaceWindow>().FirstOrDefault(w => w.IsVisible) is { } dialog) return dialog;
                await Task.Delay(20);
            }
            throw new Exception("Prefab source preview unavailable");
        }
        T Find<T>(PrefabSourceReplaceWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(PrefabSourceReplaceWindow dialog, string name) =>
            Find<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var pending = ReplacePrefabSourceAsync();
        var preview = await Open();
        if (!Find<TextBlock>(preview, "ReplacePrefabBeforeDetails").Text!.Contains("Before source") ||
            !Find<TextBlock>(preview, "ReplacePrefabAfterDetails").Text!.Contains("After source") ||
            !Find<SelectableTextBlock>(preview, "ReplacePrefabChanges").Text!.Contains("forge.collider2d.box") ||
            !(await File.ReadAllBytesAsync(path)).SequenceEqual(before))
            throw new Exception("Replacement preview did not describe the exact untouched source");
        Click(preview, "ReplacePrefabCancel");
        if (await pending || Backups().Length != 0 || !ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Cancelled replacement wrote data");

        pending = ReplacePrefabSourceAsync(); preview = await Open();
        await File.AppendAllTextAsync(path, "\n");
        byte[] stale = await File.ReadAllBytesAsync(path);
        Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(stale) || Backups().Length != 0 ||
            !ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Confirmed stale revision overwritten");
        await File.WriteAllBytesAsync(path, before);

        pending = ReplacePrefabSourceAsync(); preview = await Open();
        RefreshHierarchy(linked);
        Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(before) || Backups().Length != 0)
            throw new Exception("Changed selection did not invalidate confirmation");
        RefreshHierarchy(independent);
        pending = ReplacePrefabSourceAsync(); preview = await Open();
        Click(preview, "ReplacePrefabConfirm");
        if (!await pending) throw new Exception("Confirmed source replacement failed");
        var updated = JsonSerializer.Deserialize<ForgePrefabManifest>(await File.ReadAllBytesAsync(path), options)!;
        var backups = Backups();
        if (updated.PrefabId != original.PrefabId || updated.Root.Id != original.Root.Id || updated.Name != original.Name ||
            updated.Root.Name != "After source" || updated.Root.Enabled || ForgeSceneTransform2D.Read(updated.Root) != nextPose ||
            SceneBox2D.Read(updated.Root) != nextBox || SceneSpritePresentation.Read(updated.Root) != nextVisual ||
            backups.Length != 1 || !(await File.ReadAllBytesAsync(backups[0])).SequenceEqual(before) ||
            Directory.GetFiles(folder, "*.tmp").Length != 0 || PrefabFilesList.Items.Count != 1 ||
            !ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled || _selectedEntityId != independent ||
            SceneBox2D.Read(Entity(linked)) != box)
            throw new Exception("Replacement changed identities, scene, catalog or backup");
        if (!await ReplacePrefabSourceAsync() || Backups().Length != 1) throw new Exception("Repeated source replacement produced a backup");
        RefreshHierarchy(linked);
        if (!await RefreshLinkedPrefabAsync() || SceneBox2D.Read(Entity(linked)) != nextBox ||
            SceneSpritePresentation.Read(Entity(linked)) != nextVisual || Entity(linked).Name != source.Name ||
            !Entity(linked).Enabled || ForgeSceneTransform2D.Read(Entity(linked)) != pose)
            throw new Exception("Explicit refresh after source replacement did not inherit expected groups");
    }

    /// <summary>Verify shared-source batch planning, actual preview, stale revisions, whole-scene scope and one undo.</summary>
    private async Task VerifyPrefabBatchRefreshAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Batch templates");
        await ShowProjectAsync(project);
        var visual = SceneSpritePresentation.Default with { TintRgb = 0x123456 };
        var box = new SceneBox2D(24, 30, Layer: 2);
        var source = visual.Write(SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), Name = "Batch source object" }, new ForgeTransform2D(30, 40, 0, 1, 1)), box));
        string first = await _projectService.CreatePrefabAsync(project, "Batch source A", source);
        string second = await _projectService.CreatePrefabAsync(project, "Batch source B", source);
        string folder = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs");
        string pathA = Path.Combine(folder, first), pathB = Path.Combine(folder, second);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };
        var manifestA = JsonSerializer.Deserialize<ForgePrefabManifest>(await File.ReadAllTextAsync(pathA), options)!;
        var manifestB = JsonSerializer.Deserialize<ForgePrefabManifest>(await File.ReadAllTextAsync(pathB), options)!;
        async Task<Guid> Insert(string file, bool linked)
        {
            RefreshPrefabs(file);
            if (!await InsertPrefabAsync(linked)) throw new Exception("Batch fixture insertion");
            return _selectedEntityId!.Value;
        }
        var a = await Insert(first, true); var b = await Insert(first, true); var locked = await Insert(first, true);
        var d = await Insert(second, true); var independent = await Insert(first, false);
        var localVisual = visual with { TintRgb = 0xCCDD11 };
        var localPose = new ForgeTransform2D(-56, 20, -12, 1.25, 0.75);
        _currentScene = _currentScene! with { Entities = _currentScene.Entities.Select(e => e.Id == b ?
            localVisual.Write(ForgeSceneTransform2D.Write(e, localPose)) with { Name = "Local B", Enabled = false } : e).ToArray() };
        Guid[] selected = [a, b, locked, independent];
        RefreshHierarchy(selectionIds: selected);
        if (!await SaveCurrentAsync()) throw new Exception("Batch fixture save");
        ResetHistory(); RefreshHierarchy(locked); OnViewStateClick(LockButton, new RoutedEventArgs());
        if (!_fixedObjects.Contains(locked)) throw new Exception("Batch fixture lock");
        RefreshHierarchy(selectionIds: selected);
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        var nextVisual = visual with { TintRgb = 0x00FFAA };
        var nextBox = box with { Width = 60 };
        await File.WriteAllTextAsync(pathA, JsonSerializer.Serialize(manifestA with
            { Root = nextVisual.Write(SceneBox2D.Write(manifestA.Root, nextBox)) }, options));
        await File.WriteAllTextAsync(pathB, JsonSerializer.Serialize(manifestB with
            { Root = SceneBox2D.Write(manifestB.Root, box with { Height = 74 }) }, options));
        var scene = _currentScene;
        if (!RefreshSelectedPrefabsButton.IsEnabled || !RefreshScenePrefabsButton.IsEnabled)
            throw new Exception("Batch actions unavailable");
        async Task<PrefabBatchRefreshWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<PrefabBatchRefreshWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Batch preview unavailable");
        }
        T Find<T>(PrefabBatchRefreshWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(PrefabBatchRefreshWindow dialog, string name) =>
            Find<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var work = RefreshPrefabBatchAsync(false); var preview = await Open();
        var summary = Find<TextBlock>(preview, "PrefabBatchSummary").Text;
        if (summary != EditorLocalization.Format("PrefabBatchSummary", 2, 2, 3, 1, 1, 1) ||
            Find<ListBox>(preview, "PrefabBatchRows").Items.Count != 2 || !ReferenceEquals(scene, _currentScene))
            throw new Exception("Batch preview counts or writes are wrong: " + summary);
        Click(preview, "PrefabBatchCancel");
        if (await work || !ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Batch cancel changed scene");

        work = RefreshPrefabBatchAsync(false); preview = await Open();
        await File.AppendAllTextAsync(pathA, "\n");
        Click(preview, "PrefabBatchApply");
        if (await work || !ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Batch stale source wrote scene");

        work = RefreshPrefabBatchAsync(false); preview = await Open();
        RefreshHierarchy(a);
        Click(preview, "PrefabBatchApply");
        if (await work || !ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Batch stale selection wrote scene");
        RefreshHierarchy(selectionIds: selected);
        work = RefreshPrefabBatchAsync(false); preview = await Open();
        Click(preview, "PrefabBatchApply");
        if (!await work || !SelectedIds().ToHashSet().SetEquals(selected) ||
            SceneBox2D.Read(Entity(a)) != nextBox || SceneSpritePresentation.Read(Entity(a)) != nextVisual ||
            SceneBox2D.Read(Entity(b)) != nextBox || SceneSpritePresentation.Read(Entity(b)) != localVisual ||
            Entity(b).Name != "Local B" || Entity(b).Enabled || ForgeSceneTransform2D.Read(Entity(b)) != localPose ||
            SceneBox2D.Read(Entity(locked)) != box || SceneBox2D.Read(Entity(independent)) != box || SceneBox2D.Read(Entity(d)) != box)
            throw new Exception("Batch selected refresh, scope or override failed");
        var selectedScene = _currentScene;
        MoveHistory(false);
        if (!ReferenceEquals(scene, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Batch undo not exactly one");
        MoveHistory(true);
        if (!ReferenceEquals(selectedScene, _currentScene)) throw new Exception("Batch redo");
        RefreshHierarchy(selectionIds: selected);
        if (!await RefreshPrefabBatchAsync(false) || !ReferenceEquals(selectedScene, _currentScene))
            throw new Exception("Batch no-op created a transaction");

        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        string absent = pathB + ".absent"; File.Move(pathB, absent);
        if (await RefreshPrefabBatchAsync(true) || !ReferenceEquals(selectedScene, _currentScene))
            throw new Exception("Missing source produced partial batch write");
        File.Move(absent, pathB);
        RefreshHierarchy(d); work = RefreshPrefabBatchAsync(true); preview = await Open();
        if (Find<ListBox>(preview, "PrefabBatchRows").Items.Count != 4) throw new Exception("Entire scene scope omitted links");
        Click(preview, "PrefabBatchApply");
        if (!await work || _selectedEntityId != d || SceneBox2D.Read(Entity(locked)) != nextBox ||
            SceneBox2D.Read(Entity(d)) != (box with { Height = 74 }) || SceneBox2D.Read(Entity(independent)) != box)
            throw new Exception("Whole-scene batch refresh");
        if (!await SaveCurrentAsync()) throw new Exception("Batch save");
        await ShowProjectAsync(project);
        if (SceneBox2D.Read(Entity(locked)) != nextBox || SceneBox2D.Read(Entity(d)) != (box with { Height = 74 }) ||
            SceneSpritePresentation.Read(Entity(b)) != localVisual || PrefabInstanceRules.CountOverrides(Entity(b)) != 1)
            throw new Exception("Batch persistence");
    }

    /// <summary>Check deliberate group reset, exact preview revision, component removal/addition and untouched baselines.</summary>
    private async Task VerifyPrefabOverrideResetAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Reset local prefab groups");
        await ShowProjectAsync(project);
        var pose = new ForgeTransform2D(21, 34, 0, 1, 1);
        var box = new SceneBox2D(37, 24, Layer: 2);
        var visual = SceneSpritePresentation.Default with { TintRgb = 0x112233, OpacityPercent = 80 };
        var decor = new SceneDecorBehaviour("rotate", 20, 0);
        var source = decor.Write(visual.Write(SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Source object" }, pose), box)));
        string file = await _projectService.CreatePrefabAsync(project, "Reset source", source);
        string path = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs", file);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };
        var manifest = JsonSerializer.Deserialize<ForgePrefabManifest>(await File.ReadAllTextAsync(path), options)!;
        RefreshPrefabs(file);
        if (!await InsertPrefabAsync(true)) throw new Exception("Reset fixture insert");
        Guid target = _selectedEntityId!.Value;
        if (ResetPrefabOverridesButton.IsEnabled || await ResetPrefabOverridesAsync()) throw new Exception("No override reset enabled");
        if (!await InsertPrefabAsync(true)) throw new Exception("Second reset fixture insert");
        Guid other = _selectedEntityId!.Value;
        var localVisual = visual with { TintRgb = 0xAABBCC, OpacityPercent = 35 };
        var localPose = new ForgeTransform2D(-56, 20, -22, 1.5, 0.75);
        var light = new PointLight2D(180, 90, 0x123456, 25);
        _currentScene = _currentScene! with { Entities = _currentScene.Entities.Select(e => e.Id == target ?
            SceneLighting2D.Write(SceneDecorBehaviour.Remove(localVisual.Write(ForgeSceneTransform2D.Write(e, localPose))), light)
                with { Name = "Local target", Enabled = false } : e).ToArray() };
        RefreshHierarchy(target);
        if (!await SaveCurrentAsync()) throw new Exception("Reset fixture save");
        ResetHistory(); RefreshHierarchy(target);
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        var originalEntity = Entity(target);
        var before = _currentScene;
        if (!ResetPrefabOverridesButton.IsEnabled || PrefabInstanceRules.CountOverrides(originalEntity) != 3)
            throw new Exception("Local override reset not offered");
        var nextBox = box with { Width = 90 };
        var nextDecor = decor with { Rate = 50 };
        var latestRoot = SceneLighting2D.Write(nextDecor.Write(SceneBox2D.Write(manifest.Root, nextBox)), light);
        latestRoot = latestRoot with { Components = latestRoot.Components.Where(c => c.TypeId != SceneSpritePresentation.TypeId).ToArray() };
        var latest = manifest with { Root = latestRoot };
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(latest, options));
        var exact = await File.ReadAllBytesAsync(path);
        OnViewStateClick(LockButton, new RoutedEventArgs());
        if (ResetPrefabOverridesButton.IsEnabled || await ResetPrefabOverridesAsync()) throw new Exception("Locked reset offered");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());

        async Task<PrefabOverrideResetWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<PrefabOverrideResetWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Reset group preview unavailable");
        }
        T Find<T>(PrefabOverrideResetWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(PrefabOverrideResetWindow dialog, string name) =>
            Find<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Check(PrefabOverrideResetWindow dialog, string key) => Find<CheckBox>(dialog, "PrefabReset_" + key).IsChecked = true;
        var pending = ResetPrefabOverridesAsync(); var preview = await Open();
        var checks = preview.GetLogicalDescendants().OfType<CheckBox>().ToArray();
        if (checks.Length != 3 || checks.Any(check => check.IsChecked == true) || Find<Button>(preview, "PrefabResetApply").IsEnabled ||
            !Find<SelectableTextBlock>(preview, "PrefabResetDetails_visual").Text!.Contains(SceneSpritePresentation.TypeId) ||
            !Find<SelectableTextBlock>(preview, "PrefabResetDetails_decoration").Text!.Contains(SceneDecorBehaviour.TypeId) ||
            Find<SelectableTextBlock>(preview, "PrefabResetDetails_lighting").Text != EditorLocalization.Get("PrefabResetValuesMatch"))
            throw new Exception("Selective reset preview does not reflect exact overrides");
        Click(preview, "PrefabResetCancel");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Reset cancel wrote scene");
        pending = ResetPrefabOverridesAsync(); preview = await Open(); Check(preview, "decoration");
        await File.AppendAllTextAsync(path, "\n"); Click(preview, "PrefabResetApply");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Stale reset revision committed");
        await File.WriteAllBytesAsync(path, exact);
        pending = ResetPrefabOverridesAsync(); preview = await Open(); Check(preview, "decoration");
        RefreshHierarchy(other); Click(preview, "PrefabResetApply");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Stale reset selection committed");
        string absent = path + ".absent"; File.Move(path, absent); RefreshHierarchy(target);
        if (await ResetPrefabOverridesAsync() || !ReferenceEquals(before, _currentScene))
            throw new Exception("Missing reset source wrote scene");
        File.Move(absent, path);

        pending = ResetPrefabOverridesAsync(); preview = await Open(); Check(preview, "decoration"); Check(preview, "lighting");
        Click(preview, "PrefabResetApply");
        if (!await pending || SceneDecorBehaviour.Read(Entity(target)) != nextDecor ||
            SceneLighting2D.Read(Entity(target)) != light || SceneSpritePresentation.Read(Entity(target)) != localVisual ||
            SceneBox2D.Read(Entity(target)) != box || PrefabInstanceRules.CountOverrides(Entity(target)) != 1 ||
            Entity(target).PrefabInstance!.Baseline["physics"] != originalEntity.PrefabInstance!.Baseline["physics"] ||
            Entity(target).PrefabInstance!.Baseline["visual"] != originalEntity.PrefabInstance!.Baseline["visual"] ||
            Entity(target).Name != "Local target" || Entity(target).Enabled || ForgeSceneTransform2D.Read(Entity(target)) != localPose ||
            PrefabInstanceRules.CountOverrides(Entity(other)) != 0 || !(await File.ReadAllBytesAsync(path)).SequenceEqual(exact))
            throw new Exception("Selective reset changed untouched group, identity or source");
        var reset = _currentScene;
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || PrefabInstanceRules.CountOverrides(Entity(target)) != 3)
            throw new Exception("Selective reset undo");
        MoveHistory(true);
        if (!ReferenceEquals(reset, _currentScene) || PrefabInstanceRules.CountOverrides(Entity(target)) != 1)
            throw new Exception("Selective reset redo");

        pending = ResetPrefabOverridesAsync(); preview = await Open(); Check(preview, "visual"); Click(preview, "PrefabResetApply");
        if (!await pending || Entity(target).Components.Any(c => c.TypeId == SceneSpritePresentation.TypeId) ||
            PrefabInstanceRules.CountOverrides(Entity(target)) != 0 || ResetPrefabOverridesButton.IsEnabled ||
            SceneBox2D.Read(Entity(target)) != box)
            throw new Exception("Explicit source removal was not restored");
        if (!await RefreshLinkedPrefabAsync() || SceneBox2D.Read(Entity(target)) != nextBox ||
            ForgeSceneTransform2D.Read(Entity(target)) != localPose || PrefabInstanceRules.CountOverrides(Entity(target)) != 0)
            throw new Exception("Reset group did not resume normal inheritance");
        if (!await SaveCurrentAsync()) throw new Exception("Reset save");
        await ShowProjectAsync(project); RefreshHierarchy(target);
        if (PrefabInstanceRules.CountOverrides(Entity(target)) != 0 || SceneDecorBehaviour.Read(Entity(target)) != nextDecor ||
            SceneLighting2D.Read(Entity(target)) != light || SceneBox2D.Read(Entity(target)) != nextBox ||
            Entity(target).Components.Any(c => c.TypeId == SceneSpritePresentation.TypeId) || ResetPrefabOverridesButton.IsEnabled)
            throw new Exception("Reset inherited state not persisted");
    }

    /// <summary>Verify the actual backup picker/preview, exact-byte restore, preserved rollback, and stale/cross-source rejection.</summary>
    private async Task VerifyPrefabBackupRestoreAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Restore template backup");
        await ShowProjectAsync(project);
        var box = new SceneBox2D(38, 24, Layer: 2);
        var source = SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Old source" }, new ForgeTransform2D(20, 30, 0, 1, 1)), box);
        string file = await _projectService.CreatePrefabAsync(project, "Restore source", source);
        string other = await _projectService.CreatePrefabAsync(project, "Other source", source);
        string folder = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs");
        string path = Path.Combine(folder, file);
        await File.AppendAllTextAsync(path, "\n"); // Prove the original exact bytes survive a restore.
        var old = await File.ReadAllBytesAsync(path);
        RefreshPrefabs(file);
        if (!RestorePrefabBackupButton.IsEnabled || !await RestorePrefabBackupAsync() ||
            _projectService.ListPrefabBackups(project, file).Length != 0)
            throw new Exception("Empty backup action");
        var next = box with { Width = 96 };
        var replacement = await _projectService.PreparePrefabReplacementAsync(project, file,
            SceneBox2D.Write(source, next) with { Name = "New source" });
        string backupFile = (await _projectService.ApplyPrefabReplacementAsync(project, replacement))!;
        string backupPath = Path.Combine(folder, backupFile);
        var current = await File.ReadAllBytesAsync(path);
        if (!(await File.ReadAllBytesAsync(backupPath)).SequenceEqual(old)) throw new Exception("Fixture backup not exact");
        // A syntactically generated backup name from another source must not be used, even if shown in the picker.
        string wrong = file + "." + Guid.NewGuid().ToString("N") + ".bak";
        File.Copy(Path.Combine(folder, other), Path.Combine(folder, wrong));
        string unrelated = other + "." + Guid.NewGuid().ToString("N") + ".bak";
        File.Copy(backupPath, Path.Combine(folder, unrelated));
        File.Copy(backupPath, Path.Combine(folder, file + ".not-a-guid.bak"));
        if (_projectService.ListPrefabBackups(project, file).Length != 2)
            throw new Exception("Backup catalog includes unrelated or malformed names");
        try { await _projectService.PreparePrefabBackupRestoreAsync(project, file, wrong); throw new Exception("Wrong backup identity accepted"); }
        catch (InvalidDataException) { }
        try { await _projectService.PreparePrefabBackupRestoreAsync(project, file, "../" + backupFile); throw new Exception("Redirected backup name accepted"); }
        catch (InvalidDataException) { }
        RefreshPrefabs(file);
        if (!await InsertPrefabAsync(true) || !await SaveCurrentAsync()) throw new Exception("Restore linked fixture");
        Guid linked = _selectedEntityId!.Value;
        ResetHistory(); RefreshHierarchy(linked); RefreshPrefabs(file);
        var scene = _currentScene;
        ForgeSceneEntity Entity() => _currentScene!.Entities.Single(e => e.Id == linked);

        async Task<T> Open<T>() where T : Window
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<T>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Backup window unavailable: " + typeof(T).Name);
        }
        T Find<T>(Window dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(Window dialog, string name) => Find<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Select(PrefabBackupPickerWindow picker, string name)
        {
            var list = Find<ListBox>(picker, "PrefabBackupList");
            var row = list.Items.Cast<string>().Single(text => text.EndsWith(name, StringComparison.Ordinal));
            list.SelectedItem = row;
            if (!Find<Button>(picker, "PrefabBackupCompare").IsEnabled) throw new Exception("Backup compare disabled");
            Click(picker, "PrefabBackupCompare");
        }
        var pending = RestorePrefabBackupAsync(); var picker = await Open<PrefabBackupPickerWindow>();
        if (Find<ListBox>(picker, "PrefabBackupList").SelectedIndex != -1 || Find<Button>(picker, "PrefabBackupCompare").IsEnabled)
            throw new Exception("Backup selected by default");
        Click(picker, "PrefabBackupCancel");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(current)) throw new Exception("Backup picker cancel changed data");
        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, wrong);
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(current)) throw new Exception("Wrong backup restored through UI");

        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backupFile);
        var preview = await Open<PrefabSourceReplaceWindow>();
        if (preview.Title != EditorLocalization.Get("PrefabBackupRestoreTitle") ||
            !Find<TextBlock>(preview, "ReplacePrefabBeforeDetails").Text!.Contains("New source") ||
            !Find<TextBlock>(preview, "ReplacePrefabAfterDetails").Text!.Contains("Old source") ||
            !(await File.ReadAllBytesAsync(path)).SequenceEqual(current))
            throw new Exception("Restore preview before/after");
        Click(preview, "ReplacePrefabCancel");
        if (await pending || _projectService.ListPrefabBackups(project, file).Length != 2 || UndoMenu.IsEnabled)
            throw new Exception("Restore preview cancel wrote backup or scene");

        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backupFile);
        preview = await Open<PrefabSourceReplaceWindow>();
        await File.AppendAllTextAsync(backupPath, "\n"); Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(current) ||
            _projectService.ListPrefabBackups(project, file).Length != 2)
            throw new Exception("Stale backup overwritten source");
        await File.WriteAllBytesAsync(backupPath, old);

        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backupFile);
        preview = await Open<PrefabSourceReplaceWindow>();
        await File.AppendAllTextAsync(path, "\n"); var stale = await File.ReadAllBytesAsync(path);
        Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(stale) ||
            _projectService.ListPrefabBackups(project, file).Length != 2)
            throw new Exception("Stale source overwritten during restore");
        await File.WriteAllBytesAsync(path, current);

        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backupFile);
        preview = await Open<PrefabSourceReplaceWindow>(); RefreshPrefabs(other); Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(current)) throw new Exception("Stale template selection restored");
        RefreshPrefabs(file);

        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backupFile);
        preview = await Open<PrefabSourceReplaceWindow>(); Click(preview, "ReplacePrefabConfirm");
        if (!await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(old) ||
            !(await File.ReadAllBytesAsync(backupPath)).SequenceEqual(old) || !ReferenceEquals(scene, _currentScene) ||
            UndoMenu.IsEnabled || SceneBox2D.Read(Entity()) != next || PrefabFilesList.Items.Count != 2 ||
            Directory.GetFiles(folder, "*.tmp").Length != 0)
            throw new Exception("Restore did not preserve exact bytes or scene");
        var backups = _projectService.ListPrefabBackups(project, file);
        if (backups.Length != 3 || !(await File.ReadAllBytesAsync(Path.Combine(folder,
            backups.Single(entry => entry.FileName != backupFile && entry.FileName != wrong).FileName))).SequenceEqual(current))
            throw new Exception("Current source not backed up before restore");

        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backupFile);
        if (!await pending || _projectService.ListPrefabBackups(project, file).Length != 3 ||
            !ReferenceEquals(scene, _currentScene)) throw new Exception("Identical backup restore created redundant copy");
        if (!await RefreshLinkedPrefabAsync() || SceneBox2D.Read(Entity()) != box || Entity().Name != "New source")
            throw new Exception("Restored template did not refresh linked groups explicitly");
    }

    /// <summary>Exercise real parent selection, tree presentation, lock/cycle safeguards and preservation of world-space authored data.</summary>
    private async Task VerifyHierarchyOrganizerAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy organizer");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, double x) => ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), Name = name }, new ForgeTransform2D(x, x / 2, 0, 1, 1));
        var parentA = Make("Parent A", 10);
        var child = Make("Child", 20) with { ParentId = parentA.Id };
        var parentB = Make("Parent B", 30);
        var grandchild = Make("Grandchild", 40) with { ParentId = child.Id };
        var locked = Make("Locked root", 50);
        var original = new[] { parentA, child, parentB, grandchild, locked };
        _currentScene = _currentScene! with { Entities = original };
        RefreshHierarchy(child.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Hierarchy fixture save");
        ResetHistory(); RefreshHierarchy(child.Id);
        var before = _currentScene;
        if (!ChangeHierarchyParentButton.IsEnabled) throw new Exception("Parent action unavailable");
        Guid[] Order() => SceneHierarchyList.Items.Cast<ForgeSceneEntity>().Select(entity => entity.Id).ToArray();
        if (!Order().SequenceEqual(original.Reverse().Select(entity => entity.Id))) throw new Exception("Flat layer order changed");
        HierarchyTreeToggle.IsChecked = true;
        if (!Order().SequenceEqual(new[] { locked.Id, parentB.Id, parentA.Id, child.Id, grandchild.Id }) ||
            !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled || _selectedEntityId != child.Id)
            throw new Exception("Tree mode order/selection/history");
        SceneHierarchySearch.Text = "Grandchild";
        await Task.Delay(30); RefreshHierarchy(grandchild.Id, preserveFilter: true);
        if (!Order().SequenceEqual(new[] { grandchild.Id }) || _selectedEntityId != grandchild.Id)
            throw new Exception("Tree search did not preserve matching object");
        SceneHierarchySearch.Text = "";
        await Task.Delay(30); RefreshHierarchy(locked.Id); OnViewStateClick(LockButton, new RoutedEventArgs());
        if (ChangeHierarchyParentButton.IsEnabled || await ChangeHierarchyParentAsync())
            throw new Exception("Locked hierarchy source offered");
        Guid[] selected = [child.Id, grandchild.Id];
        RefreshHierarchy(selectionIds: selected);
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(entity => entity.Id == id);
        async Task<HierarchyParentWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<HierarchyParentWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Parent preview did not open");
        }
        T Find<T>(HierarchyParentWindow window, string name) where T : Control =>
            window.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(HierarchyParentWindow window, string name) => Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        HierarchyParentChoice[] Choices(HierarchyParentWindow window) =>
            Find<ListBox>(window, "HierarchyParentChoices").Items.Cast<HierarchyParentChoice>().ToArray();
        void Choose(HierarchyParentWindow window, Guid? id) =>
            Find<ListBox>(window, "HierarchyParentChoices").SelectedItem = Choices(window).Single(choice => choice.ParentId == id);
        var pending = ChangeHierarchyParentAsync(); var preview = await Open();
        var choices = Choices(preview);
        if (Find<Button>(preview, "HierarchyParentApply").IsEnabled ||
            choices.Length != 3 || choices.Any(choice => choice.ParentId == child.Id || choice.ParentId == grandchild.Id || choice.ParentId == locked.Id) ||
            Find<TextBlock>(preview, "HierarchyParentSummary").Text != EditorLocalization.Format("HierarchyParentSummary", 1, child.Name))
            throw new Exception("Incorrect parent options or selected branch roots");
        Choose(preview, parentA.Id);
        if (Find<Button>(preview, "HierarchyParentApply").IsEnabled) throw new Exception("Identical parent enabled");
        Find<TextBox>(preview, "HierarchyParentSearch").Text = parentB.Id.ToString("D");
        await Task.Delay(30);
        if (Choices(preview).Length != 2 || !Choices(preview).Any(choice => choice.ParentId == parentB.Id))
            throw new Exception("Parent UUID search");
        Click(preview, "HierarchyParentCancel");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Cancelled hierarchy edit changed data");

        pending = ChangeHierarchyParentAsync(); preview = await Open(); Choose(preview, parentB.Id);
        RefreshHierarchy(parentA.Id); Click(preview, "HierarchyParentApply");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Stale hierarchy selection committed");
        RefreshHierarchy(selectionIds: selected);
        pending = ChangeHierarchyParentAsync(); preview = await Open(); Choose(preview, parentB.Id);
        _fixedObjects.Add(parentB.Id); Click(preview, "HierarchyParentApply");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Stale locked destination committed");
        _fixedObjects.Remove(parentB.Id);

        pending = ChangeHierarchyParentAsync(); preview = await Open(); Choose(preview, parentB.Id);
        Click(preview, "HierarchyParentApply");
        if (!await pending || Entity(child.Id).ParentId != parentB.Id || Entity(grandchild.Id).ParentId != child.Id ||
            !SelectedIds().ToHashSet().SetEquals(selected) || !_currentScene!.Entities.Select(e => e.Id).SequenceEqual(original.Select(e => e.Id)) ||
            original.Any(entity => !ReferenceEquals(entity.Components, Entity(entity.Id).Components)) ||
            !Order().SequenceEqual(new[] { locked.Id, parentB.Id, child.Id, grandchild.Id, parentA.Id }))
            throw new Exception("Reparent changed poses, nested links, order or selection");
        var changed = _currentScene;
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Parent change undo is not one step");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene) || Entity(child.Id).ParentId != parentB.Id)
            throw new Exception("Parent change redo");
        HierarchyTreeToggle.IsChecked = false;
        if (!Order().SequenceEqual(original.Reverse().Select(e => e.Id)) || !ReferenceEquals(changed, _currentScene))
            throw new Exception("Returning to flat view changed layer order");

        try { SceneHierarchy2D.Reparent(_currentScene!.Entities, new HashSet<Guid> { parentB.Id }, grandchild.Id, _fixedObjects);
            throw new Exception("Cycle destination accepted"); } catch (InvalidDataException) { }
        try { ProjectService.ValidateLinkedPrefabScene([parentA with { ParentId = child.Id }, child]);
            throw new Exception("Parent cycle accepted"); } catch (InvalidDataException) { }
        try { ProjectService.ValidateLinkedPrefabScene([parentA with { ParentId = parentA.Id }]);
            throw new Exception("Self-parent accepted"); } catch (InvalidDataException) { }
        var deep = new List<ForgeSceneEntity>();
        for (int i = 0; i <= SceneHierarchy2D.MaxDepth; i++)
            deep.Add(Make("Depth " + i, 0) with { ParentId = deep.Count == 0 ? null : deep[^1].Id });
        if (SceneHierarchy2D.TreeRows(deep.ToArray())[^1].Depth != SceneHierarchy2D.MaxDepth)
            throw new Exception("Valid depth boundary rejected");
        deep.Add(Make("Too deep", 0) with { ParentId = deep[^1].Id });
        try { SceneHierarchy2D.Validate(deep.ToArray()); throw new Exception("Depth limit ignored"); }
        catch (InvalidDataException) { }

        if (!await SaveCurrentAsync()) throw new Exception("Hierarchy save after reparent");
        await ShowProjectAsync(project);
        if (Entity(child.Id).ParentId != parentB.Id || Entity(grandchild.Id).ParentId != child.Id ||
            original.Any(entity => ForgeSceneTransform2D.Read(entity) != ForgeSceneTransform2D.Read(Entity(entity.Id))))
            throw new Exception("Hierarchy and world transforms did not persist");
        OnRunClick(this, new RoutedEventArgs());
        try
        {
            await Task.Delay(150);
            var frame = _runtimeService?.CaptureSnapshot() ?? throw new Exception("Hierarchy runtime unavailable");
            if (original.Any(entity => frame.Single(e => e.Id == entity.Id).Transform != ForgeSceneTransform2D.Read(entity)))
                throw new Exception("Organizational parent unexpectedly changed runtime position");
        }
        finally { StopRuntime(); }
        RefreshHierarchy(selectionIds: selected);
        pending = ChangeHierarchyParentAsync(); preview = await Open(); Choose(preview, null); Click(preview, "HierarchyParentApply");
        if (!await pending || Entity(child.Id).ParentId != null || Entity(grandchild.Id).ParentId != child.Id)
            throw new Exception("Unparent did not preserve internal branch");
        if (!await SaveCurrentAsync()) throw new Exception("Hierarchy detach save");
    }

    /// <summary>Exercise real branch transform dialog, exact parent pivot, hidden/disabled members, locks and F5.</summary>
    private async Task VerifyHierarchyTransformAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy branch transform");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, double x, double y, Guid? parent = null, bool enabled = true) =>
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent, Enabled = enabled },
                new ForgeTransform2D(x, y, 0, 1, 1));
        var parent = Make("Parent", 10, 20);
        var child = Make("Child", 14, 20, parent.Id);
        var grandchild = Make("Grandchild", 14, 23, child.Id, false);
        var other = Make("Other", 50, 60);
        var original = new[] { grandchild, other, parent, child };
        _currentScene = _currentScene! with { Entities = original };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Branch fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id);
        var before = _currentScene;
        if (!HierarchyTransformButton.IsEnabled || !SceneHierarchy2D.Subtree(original, parent.Id).Select(x => x.Id)
            .SequenceEqual(new[] { grandchild.Id, parent.Id, child.Id })) throw new Exception("Branch membership or order");
        RefreshHierarchy(other.Id);
        if (HierarchyTransformButton.IsEnabled || await TransformHierarchyBranchAsync()) throw new Exception("Leaf branch offered");
        RefreshHierarchy(parent.Id); _hiddenObjects.Add(child.Id); _fixedObjects.Add(grandchild.Id);
        RefreshHierarchy(parent.Id);
        if (HierarchyTransformButton.IsEnabled || await TransformHierarchyBranchAsync()) throw new Exception("Locked inactive descendant not protected");
        _fixedObjects.Clear(); RefreshHierarchy(parent.Id);
        SceneHierarchySearch.Text = "Parent"; await Task.Delay(30); RefreshHierarchy(parent.Id, preserveFilter: true);
        async Task<GroupPivotWindow> Open()
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<GroupPivotWindow>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Branch transform preview did not open");
        }
        T Find<T>(GroupPivotWindow window, string name) where T : Control =>
            window.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(GroupPivotWindow window, string name) => Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Input(GroupPivotWindow window, string name, string value) => Find<TextBox>(window, "GroupPivot" + name).Text = value;
        async Task Apply(GroupPivotWindow window)
        {
            for (int i = 0; i < 100 && !Find<Button>(window, "GroupPivotApply").IsEnabled; i++) await Task.Delay(20);
            if (!Find<Button>(window, "GroupPivotApply").IsEnabled) throw new Exception("Branch apply unavailable");
            Click(window, "GroupPivotApply");
        }
        var pending = TransformHierarchyBranchAsync(); var dialog = await Open();
        if (dialog.Title != EditorLocalization.Get("HierarchyTransformTitle") || Find<TextBlock>(dialog, "GroupPivotCenter").Text !=
            EditorLocalization.Format("HierarchyTransformCenter", "10", "20")) throw new Exception("Incorrect branch pivot");
        Input(dialog, "Scale", "10000000"); await Apply(dialog);
        for (int i = 0; i < 100 && string.IsNullOrEmpty(Find<TextBlock>(dialog, "GroupPivotError").Text); i++) await Task.Delay(20);
        if (!dialog.IsVisible || string.IsNullOrEmpty(Find<TextBlock>(dialog, "GroupPivotError").Text))
            throw new Exception("Invalid branch bounds accepted");
        Click(dialog, "GroupPivotCancel");
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Branch cancel changed data");
        pending = TransformHierarchyBranchAsync(); dialog = await Open(); Input(dialog, "ShiftX", "0"); await Apply(dialog);
        if (!await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Branch no-op made history");
        pending = TransformHierarchyBranchAsync(); dialog = await Open(); Input(dialog, "ShiftX", "5");
        _fixedObjects.Add(grandchild.Id); await Apply(dialog);
        if (await pending || !ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Stale descendant lock bypassed");
        _fixedObjects.Clear(); RefreshHierarchy(parent.Id, preserveFilter: true);
        pending = TransformHierarchyBranchAsync(); dialog = await Open(); Input(dialog, "ShiftX", "5"); Input(dialog, "ShiftY", "-2");
        Input(dialog, "Angle", "90"); Input(dialog, "Scale", "2"); await Apply(dialog);
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        if (!await pending || ForgeSceneTransform2D.Read(Entity(parent.Id)) != new ForgeTransform2D(15, 18, 90, 2, 2) ||
            ForgeSceneTransform2D.Read(Entity(child.Id)) != new ForgeTransform2D(15, 26, 90, 2, 2) ||
            ForgeSceneTransform2D.Read(Entity(grandchild.Id)) != new ForgeTransform2D(9, 26, 90, 2, 2) ||
            !ReferenceEquals(other, Entity(other.Id)) || Entity(grandchild.Id).Enabled || Entity(grandchild.Id).ParentId != child.Id ||
            Entity(child.Id).ParentId != parent.Id || !_currentScene!.Entities.Select(e => e.Id).SequenceEqual(original.Select(e => e.Id)) ||
            _selectedEntityId != parent.Id || SceneHierarchySearch.Text != "Parent") throw new Exception("Whole branch transform incorrect");
        var changed = _currentScene; MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Branch transform undo not atomic");
        MoveHistory(true); if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Branch transform redo");
        SceneHierarchySearch.Text = ""; _hiddenObjects.Clear(); RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Branch transform save");
        await ShowProjectAsync(project);
        if (ForgeSceneTransform2D.Read(Entity(child.Id)) != new ForgeTransform2D(15, 26, 90, 2, 2)) throw new Exception("Branch pose persistence");
        OnRunClick(this, new RoutedEventArgs());
        try
        {
            await Task.Delay(150);
            var frame = _runtimeService?.CaptureSnapshot() ?? throw new Exception("Branch F5 unavailable");
            if (frame.Any(e => e.Id == grandchild.Id) || frame.Single(e => e.Id == child.Id).Transform != ForgeSceneTransform2D.Read(Entity(child.Id)) ||
                frame.Single(e => e.Id == parent.Id).Transform != ForgeSceneTransform2D.Read(Entity(parent.Id)))
                throw new Exception("Branch runtime world pose mismatch");
        }
        finally { StopRuntime(); }
    }

    /// <summary>Select a complete branch independent of the filter; use existing copy/duplicate plans with remapped internal UUIDs.</summary>
    private async Task VerifyHierarchyBranchSelectionAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy branch selection");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, double x, Guid? parent = null) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent }, new ForgeTransform2D(x, 0, 0, 1, 1));
        var outer = Make("Outer", 0);
        var parent = Make("Parent", 10, outer.Id);
        var child = Make("Child", 20, parent.Id);
        var grandchild = Make("Grandchild", 30, child.Id);
        var original = new[] { grandchild, outer, parent, child };
        _currentScene = _currentScene! with { Entities = original };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Branch selection fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id);
        var before = _currentScene;
        _hiddenObjects.Add(child.Id); _fixedObjects.Add(grandchild.Id);
        SceneHierarchySearch.Text = "Parent"; await Task.Delay(30);
        RefreshHierarchy(parent.Id, preserveFilter: true);
        if (!HierarchySelectBranchButton.IsEnabled || HierarchyTransformButton.IsEnabled) throw new Exception("Branch selection lock availability");
        HierarchySelectBranchButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var ids = new[] { parent.Id, child.Id, grandchild.Id }.ToHashSet();
        if (!ids.SetEquals(SelectedIds()) || SceneHierarchySearch.Text != "" || !ReferenceEquals(before, _currentScene) ||
            UndoMenu.IsEnabled || !_hiddenObjects.Contains(child.Id) || !_fixedObjects.Contains(grandchild.Id) ||
            GroupTransformButton.IsEnabled || HierarchySelectBranchButton.IsEnabled) throw new Exception("Complete branch selection or lock protection");
        CopySelection(false); PasteSelection(true);
        var inserted = _currentScene!.Entities[^3..];
        if (inserted.Any(e => ids.Contains(e.Id)) || inserted[2].ParentId != inserted[1].Id ||
            inserted[0].ParentId != inserted[2].Id || inserted[1].ParentId != outer.Id ||
            inserted.Select(ForgeSceneTransform2D.Read).SequenceEqual(original.Where(e => ids.Contains(e.Id)).Select(ForgeSceneTransform2D.Read)) == false)
            throw new Exception("Branch clipboard identity, pose or nesting");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || !ids.SetEquals(SelectedIds()) || UndoMenu.IsEnabled)
            throw new Exception("Branch paste undo");
        DuplicateSelection();
        var copies = _currentScene!.Entities[^3..];
        if (copies.Any(e => ids.Contains(e.Id)) || copies[2].ParentId != copies[1].Id || copies[0].ParentId != copies[2].Id ||
            copies[1].ParentId != outer.Id || ForgeSceneTransform2D.Read(copies[1]).PositionX - ForgeSceneTransform2D.Read(copies[2]).PositionX != -10)
            throw new Exception("Branch duplicate did not preserve nesting or relative coordinates");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Branch duplicate undo");
        RefreshHierarchy(grandchild.Id);
        if (HierarchySelectBranchButton.IsEnabled || SelectHierarchyBranch()) throw new Exception("Leaf offered branch selection");
        _hiddenObjects.Clear(); _fixedObjects.Clear(); RefreshHierarchy(parent.Id);
    }

    /// <summary>Verify version-two branch saving/insertion from the real editor, legacy isolation, asset scans and whole-tree identities.</summary>
    private async Task VerifyBranchPrefabAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Branch templates");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = "Assets/Sprites/branch.png";
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"), Path.Combine(directory, asset));
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, double x, Guid? parent = null, bool enabled = true) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent, Enabled = enabled },
            new ForgeTransform2D(x, x / 2, 0, 1, 1));
        var outer = Make("Outer", 0);
        var parent = Make("Parent", 10, outer.Id);
        var child = ForgeSceneSprite2D.Write(Make("Child", 20, parent.Id), asset);
        var grandchild = Make("Grandchild", 30, child.Id, false);
        var original = new[] { grandchild, outer, child, parent };
        _currentScene = _currentScene! with { Entities = original };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Branch prefab fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id);
        var baseline = _currentScene!;
        string scenePath = baseline.SceneFilePath;
        var sceneBytes = await File.ReadAllBytesAsync(scenePath);
        PrefabNameInput.Text = "Branch";
        if (!SaveBranchPrefabButton.IsVisible || !SaveBranchPrefabButton.IsEnabled || SavePrefabButton.IsEnabled ||
            !await SavePrefabAsync(true) || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled ||
            !Enumerable.SequenceEqual(sceneBytes, await File.ReadAllBytesAsync(scenePath)))
            throw new Exception("Branch prefab save UI mutated the scene");
        string file = (string)PrefabFilesList.SelectedItem!;
        string path = Path.Combine(directory, "Prefabs", file);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };
        var originalBytes = await File.ReadAllBytesAsync(path);
        var manifest = JsonSerializer.Deserialize<ForgePrefabManifest>(originalBytes, options)!;
        var source = await _projectService.ReadPrefabEntitiesAsync(project, file);
        if (manifest.SchemaVersion != 2 || manifest.RootIndex != 2 || manifest.Children?.Length != 2 ||
            !source.Select(e => e.Name).SequenceEqual(new[] { "Grandchild", "Child", "Parent" }) ||
            source[2].ParentId is not null || source[1].ParentId != source[2].Id || source[0].ParentId != source[1].Id ||
            source.Any(e => original.Any(o => o.Id == e.Id) || e.PrefabInstance != null) || source[0].Enabled ||
            ForgeSceneSprite2D.ReadAssetPath(source[1]) != asset || !InsertPrefabButton.IsEnabled || InsertLinkedPrefabButton.IsEnabled ||
            !RestorePrefabBackupButton.IsEnabled || !ReplacePrefabSourceButton.IsEnabled ||
            PrefabKindText.Text != EditorLocalization.Get("PrefabBranchKind"))
            throw new Exception("Branch manifest, kind or unsupported action availability");
        async Task Reject(Func<Task> action, string error)
        {
            try { await action(); } catch (InvalidDataException) { return; }
            throw new Exception(error);
        }
        await Reject(async () => { _ = await _projectService.InstantiatePrefabAsync(project, file); }, "Legacy API truncated branch");
        await Reject(async () => { _ = await _projectService.InstantiateLinkedPrefabAsync(project, file); }, "Branch accepted linked insertion");
        await Reject(async () => { _ = await _projectService.PreparePrefabReplacementAsync(project, file, outer); }, "Single source replacement accepted branch");
        if (await InsertPrefabAsync(true) || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Branch linked rejection made scene edit");
        var badPath = Path.Combine(directory, "Prefabs", "Broken branch.forgePrefab");
        var linked = new ForgePrefabInstance { PrefabId = manifest.PrefabId };
        foreach (var bad in new[]
        {
            manifest with { RootIndex = 3 },
            manifest with { SchemaVersion = 1 },
            manifest with { Children = [manifest.Children![0] with { ParentId = Guid.NewGuid() }, manifest.Children[1]] },
            manifest with { Children = [manifest.Children![0] with { Id = manifest.Root.Id }, manifest.Children[1]] },
            manifest with { Children = [manifest.Children![0] with { ParentId = null }, manifest.Children[1]] },
            manifest with { Children = [manifest.Children![0] with { ParentId = manifest.Children[0].Id }, manifest.Children[1]] },
            manifest with { Children = [manifest.Children![0] with { PrefabInstance = linked }, manifest.Children[1]] }
        })
        {
            await File.WriteAllTextAsync(badPath, JsonSerializer.Serialize(bad, options));
            await Reject(async () => { _ = await _projectService.InstantiatePrefabEntitiesAsync(project, Path.GetFileName(badPath)); }, "Malformed branch accepted");
        }
        File.Delete(badPath);
        // Existing v1 source and linked actions still work when a v2 source is present in the same UUID catalog.
        string single = await _projectService.CreatePrefabAsync(project, "Single", outer);
        var singleBytes = await File.ReadAllBytesAsync(Path.Combine(directory, "Prefabs", single));
        using (var json = JsonDocument.Parse(singleBytes))
            if (json.RootElement.TryGetProperty("children", out _) || json.RootElement.TryGetProperty("root_index", out _))
                throw new Exception("Version-one wire format changed");
        RefreshPrefabs(single);
        if (!InsertLinkedPrefabButton.IsEnabled || !await InsertPrefabAsync(true)) throw new Exception("V1 linked insertion with branch catalog");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("V1 undo after branch source");
        RefreshPrefabs(file);
        if (!await InsertPrefabAsync()) throw new Exception("Branch insert UI failed");
        var copies = _currentScene!.Entities[^3..];
        if (copies.Any(e => source.Any(o => o.Id == e.Id) || original.Any(o => o.Id == e.Id) || e.PrefabInstance != null) ||
            copies[2].ParentId != null || copies[1].ParentId != copies[2].Id || copies[0].ParentId != copies[1].Id ||
            _selectedEntityId != copies[2].Id || !copies.Select(ForgeSceneTransform2D.Read).SequenceEqual(source.Select(ForgeSceneTransform2D.Read)) ||
            !source.Select(e => e.Enabled).SequenceEqual(copies.Select(e => e.Enabled)))
            throw new Exception("Branch insertion nesting, identity, pose or selection");
        var inserted = _currentScene;
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || !File.Exists(path)) throw new Exception("Branch insert not one undo");
        MoveHistory(true);
        if (!ReferenceEquals(inserted, _currentScene)) throw new Exception("Branch redo");
        if (!await InsertPrefabAsync()) throw new Exception("Second branch insertion");
        var second = _currentScene!.Entities[^3..];
        if (second.Any(e => copies.Any(o => o.Id == e.Id)) || second[0].ParentId != second[1].Id || second[1].ParentId != second[2].Id)
            throw new Exception("Branch copies share identities");
        MoveHistory(false);
        if (!await SaveCurrentAsync()) throw new Exception("Branch scene persistence");
        await ShowProjectAsync(project);
        if (_currentScene!.Entities.Single(e => e.Id == copies[0].Id).ParentId != copies[1].Id)
            throw new Exception("Copied nesting lost on reopen");

        // A missing child resource is reported by read-only audits and rejects the whole insertion.
        var missingRoot = Make("Missing root", 50);
        var missingChild = ForgeSceneSprite2D.Write(Make("Missing child", 60, missingRoot.Id), "Assets/Sprites/absent-branch.png");
        string missing = await _projectService.CreateBranchPrefabAsync(project, "Missing branch", [missingRoot, missingChild], missingRoot.Id);
        var audit = await _projectService.InspectSpriteAssetsAsync(project);
        var inspected = await _projectService.InspectProjectAsync(project);
        if (audit.Single(r => r.AssetPath.EndsWith("/absent-branch.png")).Status != AssetAuditStatus.MissingOrUnsafe ||
            !audit.Single(r => r.AssetPath.EndsWith("/absent-branch.png")).References.Any(r => r.Contains("Prefabs/" + missing)) ||
            !inspected.Issues.Any(r => r.Code == "PI_SPRITE_MISSING" && r.Location.Contains(missing)))
            throw new Exception("Branch child resource not audited");
        RefreshPrefabs(missing); var unchanged = _currentScene;
        if (await InsertPrefabAsync() || !ReferenceEquals(unchanged, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Missing child sprite allowed partial insert");
        File.Delete(Path.Combine(directory, "Prefabs", missing));

        // Internal native-physics joint targets are copied, not bound to the source scene.
        var anchor = SceneBox2D.Write(Make("Anchor", 60), new SceneBox2D(10, 10));
        var body = SceneBox2D.Write(Make("Body", 90, anchor.Id), new SceneBox2D(10, 10, Dynamic: true));
        body = SceneDistanceJoint2D.Write(body, new SceneDistanceJoint2D(anchor.Id, Length: 30));
        string jointFile = await _projectService.CreateBranchPrefabAsync(project, "Joint branch", [body, anchor], anchor.Id);
        if ((await _projectService.PrepareBranchPrefabReplacementAsync(project, jointFile, [body, anchor], anchor.Id)).Changed)
            throw new Exception("Equivalent branch joint snapshot should be a no-op");
        var joints = await _projectService.InstantiatePrefabEntitiesAsync(project, jointFile);
        if (SceneDistanceJoint2D.Read(joints[0])?.Target != joints[1].Id || joints[0].ParentId != joints[1].Id || joints[1].Id == anchor.Id)
            throw new Exception("Branch joint remap");
        var external = SceneBox2D.Write(Make("External", 100), new SceneBox2D(10, 10));
        var externalBody = SceneDistanceJoint2D.Write(body, new SceneDistanceJoint2D(external.Id, Length: 20));
        await Reject(async () => { _ = await _projectService.CreateBranchPrefabAsync(project, "External joint", [anchor, externalBody, external], anchor.Id); },
            "External joint silently removed");
        var linkedChild = (await _projectService.InstantiateLinkedPrefabAsync(project, single)) with { ParentId = parent.Id };
        await Reject(async () => { _ = await _projectService.CreateBranchPrefabAsync(project, "Linked branch", [outer, parent, linkedChild], parent.Id); },
            "Branch saved nested linked metadata");
        var target = await _projectService.CreateSceneAsync(project, "Archive target");
        var portalRoot = Make("Portal root", 70);
        var portalChild = SceneBox2D.Write(Make("Portal child", 80, portalRoot.Id),
            new SceneBox2D(10, 10, IsTrigger: true, TriggerAction: 7, TargetScene: target.SceneId));
        string portal = await _projectService.CreateBranchPrefabAsync(project, "Portal branch", [portalRoot, portalChild], portalRoot.Id);
        await Reject(() => _projectService.ArchiveSceneAsync(project, _currentScene!, target.SceneId), "Branch child portal did not block archive");
        if (!File.Exists(target.SceneFilePath)) throw new Exception("Branch portal archive changed scene");
        File.Delete(Path.Combine(directory, "Prefabs", portal));
        var cloned = await _projectService.CreateFromTemplateAsync(root.FullName, "Branch project clone", directory);
        if (!Enumerable.SequenceEqual(originalBytes, await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(cloned.ProjectFilePath)!, "Prefabs", file))) ||
            (await _projectService.InstantiatePrefabEntitiesAsync(cloned, file)).Length != 3)
            throw new Exception("Project template omitted branch source");
        // Source absence must not prevent materialized branch runtime.
        File.Delete(path);
        OnRunClick(this, new RoutedEventArgs());
        try
        {
            await Task.Delay(150);
            var frame = _runtimeService?.CaptureSnapshot() ?? throw new Exception("Branch prefab F5 unavailable");
            if (frame.Any(e => e.Id == copies[0].Id) || frame.Single(e => e.Id == copies[1].Id).Transform != ForgeSceneTransform2D.Read(copies[1]) ||
                frame.Single(e => e.Id == copies[2].Id).Transform != ForgeSceneTransform2D.Read(copies[2]))
                throw new Exception("Branch prefab F5 materialized poses");
        }
        finally { StopRuntime(); }
    }

    /// <summary>Exercise whole-branch revision preview, canonical no-op, locks, exact backups and rollback in the actual editor.</summary>
    private async Task VerifyBranchPrefabRevisionsAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Branch source revisions");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, double x, Guid? parent = null) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent }, new ForgeTransform2D(x, 0, 0, 1, 1));
        var outer = Make("Outer", 0);
        var parent = Make("Parent", 10, outer.Id);
        var child = Make("Old child", 20, parent.Id);
        var original = new[] { child, outer, parent };
        _currentScene = _currentScene! with { Entities = original };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Branch revision fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id);
        var file = await _projectService.CreateBranchPrefabAsync(project, "Branch rev", original, parent.Id);
        string folder = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs");
        string path = Path.Combine(folder, file);
        await File.AppendAllTextAsync(path, "\n");
        var old = await File.ReadAllBytesAsync(path);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var oldManifest = JsonSerializer.Deserialize<ForgePrefabManifest>(old, options)!;
        RefreshPrefabs(file);
        if (!ReplacePrefabSourceButton.IsEnabled || !RestorePrefabBackupButton.IsEnabled || InsertLinkedPrefabButton.IsEnabled ||
            !await ReplacePrefabSourceAsync() || _projectService.ListPrefabBackups(project, file).Length != 0 ||
            !(await File.ReadAllBytesAsync(path)).SequenceEqual(old)) throw new Exception("Equivalent branch source changed");
        // Both independently inserted records must remain as authored while replacing the source.
        if (!await InsertPrefabAsync()) throw new Exception("Branch revision copy fixture");
        var materialized = _currentScene!.Entities[^2..];
        var grandchild = Make("Added grandchild", 35, child.Id);
        var changedChild = ForgeSceneTransform2D.Write(child with { Name = "New child" }, new ForgeTransform2D(25, 4, 17, 1, 2));
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Select(e => e.Id == child.Id ? changedChild : e).Append(grandchild).ToArray() };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Branch revision changed fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id); RefreshPrefabs(file);
        var baseline = _currentScene;
        _fixedObjects.Add(grandchild.Id); RefreshHierarchy(parent.Id);
        if (ReplacePrefabSourceButton.IsEnabled || await ReplacePrefabSourceAsync()) throw new Exception("Locked descendant source replacement offered");
        _fixedObjects.Clear(); RefreshHierarchy(parent.Id);
        async Task<T> Open<T>() where T : Window
        {
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<T>().FirstOrDefault(w => w.IsVisible) is { } w) return w;
                await Task.Delay(20);
            }
            throw new Exception("Branch revision dialog unavailable " + typeof(T).Name);
        }
        T Find<T>(Window window, string name) where T : Control => window.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(Window window, string name) => Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Select(PrefabBackupPickerWindow picker, string name)
        {
            var list = Find<ListBox>(picker, "PrefabBackupList");
            list.SelectedItem = list.Items.Cast<string>().Single(text => text.EndsWith(name, StringComparison.Ordinal));
            Click(picker, "PrefabBackupCompare");
        }
        var pending = ReplacePrefabSourceAsync(); var preview = await Open<PrefabSourceReplaceWindow>();
        if (!Find<TextBlock>(preview, "ReplacePrefabBeforeDetails").Text!.Contains("Old child") ||
            !Find<TextBlock>(preview, "ReplacePrefabAfterDetails").Text!.Contains("Added grandchild") ||
            !Find<TextBlock>(preview, "ReplacePrefabAfterDetails").Text!.Contains("New child") ||
            !Find<TextBlock>(preview, "ReplacePrefabBeforeDetails").Text!.Contains(oldManifest.Root.Id.ToString("D")) ||
            !(await File.ReadAllBytesAsync(path)).SequenceEqual(old))
            throw new Exception("Branch full replacement preview incomplete");
        Click(preview, "ReplacePrefabCancel");
        if (await pending || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled ||
            _projectService.ListPrefabBackups(project, file).Length != 0) throw new Exception("Branch replacement cancel changed data");
        pending = ReplacePrefabSourceAsync(); preview = await Open<PrefabSourceReplaceWindow>();
        _fixedObjects.Add(grandchild.Id); Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(old)) throw new Exception("Stale branch lock bypassed");
        _fixedObjects.Clear(); RefreshHierarchy(parent.Id);
        pending = ReplacePrefabSourceAsync(); preview = await Open<PrefabSourceReplaceWindow>();
        RefreshHierarchy(outer.Id); Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(old)) throw new Exception("Stale branch selection bypassed");
        RefreshHierarchy(parent.Id);
        pending = ReplacePrefabSourceAsync(); preview = await Open<PrefabSourceReplaceWindow>();
        await File.AppendAllTextAsync(path, "\n"); var stale = await File.ReadAllBytesAsync(path); Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(stale) || _projectService.ListPrefabBackups(project, file).Length != 0)
            throw new Exception("Stale branch revision overwritten");
        await File.WriteAllBytesAsync(path, old);
        pending = ReplacePrefabSourceAsync(); preview = await Open<PrefabSourceReplaceWindow>(); Click(preview, "ReplacePrefabConfirm");
        if (!await pending || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || _currentScene!.Entities.Single(e => e.Id == materialized[0].Id).Name != materialized[0].Name)
            throw new Exception("Branch source replacement changed scene");
        var updated = await File.ReadAllBytesAsync(path);
        var newManifest = JsonSerializer.Deserialize<ForgePrefabManifest>(updated, options)!;
        var members = newManifest.OrderedEntities();
        if (oldManifest.PrefabId != newManifest.PrefabId || oldManifest.Root.Id != newManifest.Root.Id ||
            members.Length != 3 || newManifest.Children!.Any(e => oldManifest.Children!.Any(o => o.Id == e.Id) || original.Any(o => o.Id == e.Id)) ||
            members.Single(e => e.Name == "New child").ParentId != newManifest.Root.Id ||
            members.Single(e => e.Name == "Added grandchild").ParentId != members.Single(e => e.Name == "New child").Id)
            throw new Exception("Branch replacement identity or internal links");
        var backup = _projectService.ListPrefabBackups(project, file).Single();
        string backupPath = Path.Combine(folder, backup.FileName);
        if (!(await File.ReadAllBytesAsync(backupPath)).SequenceEqual(old)) throw new Exception("Branch backup bytes changed");
        if (!await ReplacePrefabSourceAsync() || _projectService.ListPrefabBackups(project, file).Length != 1 ||
            !(await File.ReadAllBytesAsync(path)).SequenceEqual(updated)) throw new Exception("Updated branch no-op created revision");
        pending = RestorePrefabBackupAsync(); var picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backup.FileName);
        preview = await Open<PrefabSourceReplaceWindow>();
        if (!Find<TextBlock>(preview, "ReplacePrefabBeforeDetails").Text!.Contains("Added grandchild") ||
            !Find<TextBlock>(preview, "ReplacePrefabAfterDetails").Text!.Contains("Old child") ||
            Find<TextBlock>(preview, "ReplacePrefabAfterDetails").Text!.Contains("Added grandchild"))
            throw new Exception("Branch restore preview did not show all objects");
        Click(preview, "ReplacePrefabCancel");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(updated)) throw new Exception("Branch backup cancel changed data");
        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backup.FileName);
        preview = await Open<PrefabSourceReplaceWindow>(); await File.AppendAllTextAsync(backupPath, "\n"); Click(preview, "ReplacePrefabConfirm");
        if (await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(updated) ||
            _projectService.ListPrefabBackups(project, file).Length != 1) throw new Exception("Stale branch backup overwritten source");
        await File.WriteAllBytesAsync(backupPath, old);
        pending = RestorePrefabBackupAsync(); picker = await Open<PrefabBackupPickerWindow>(); Select(picker, backup.FileName);
        preview = await Open<PrefabSourceReplaceWindow>(); Click(preview, "ReplacePrefabConfirm");
        var backups = _projectService.ListPrefabBackups(project, file);
        if (!await pending || !(await File.ReadAllBytesAsync(path)).SequenceEqual(old) ||
            !(await File.ReadAllBytesAsync(backupPath)).SequenceEqual(old) || !ReferenceEquals(baseline, _currentScene) ||
            UndoMenu.IsEnabled || Directory.GetFiles(folder, "*.tmp").Length != 0)
            throw new Exception("Branch restore failed exact bytes or scene");
        backups = _projectService.ListPrefabBackups(project, file);
        if (backups.Length != 2 || !(await File.ReadAllBytesAsync(Path.Combine(folder, backups.Single(e => e.FileName != backup.FileName).FileName))).SequenceEqual(updated))
            throw new Exception("Branch restore did not back up current revision");
    }

    /// <summary>Fold real tree rows, preserve world data, reveal selection and search, and isolate fold flags by scene.</summary>
    private async Task VerifyHierarchyCollapseAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy folds");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, Guid? parent = null) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent }, new ForgeTransform2D(0, 0, 0, 1, 1));
        var parent = Make("Parent");
        var child = Make("Child", parent.Id);
        var grandchild = Make("Grandchild", child.Id);
        var sibling = Make("Sibling", parent.Id);
        var other = Make("Other");
        var original = new[] { parent, child, grandchild, sibling, other };
        _currentScene = _currentScene! with { Entities = original };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Folds fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id);
        var baseline = _currentScene;
        _hiddenObjects.Add(grandchild.Id); _fixedObjects.Add(grandchild.Id);
        HierarchyTreeToggle.IsChecked = true;
        Guid[] Order() => SceneHierarchyList.Items.Cast<ForgeSceneEntity>().Select(e => e.Id).ToArray();
        if (!Order().SequenceEqual(new[] { other.Id, parent.Id, sibling.Id, child.Id, grandchild.Id }) ||
            !HierarchyCollapseActions.IsVisible || !HierarchyCollapseAllButton.IsEnabled || HierarchyExpandAllButton.IsEnabled)
            throw new Exception("Initial tree fold actions");
        async Task<Button> Arrow(Guid id)
        {
            for (int i = 0; i < 100; i++)
            {
                if (SceneHierarchyList.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Tag is Guid tag && tag == id) is { } b) return b;
                await Task.Delay(20);
            }
            throw new Exception("Tree row arrow not realized: " + id);
        }
        RefreshHierarchy(selectionIds: [grandchild.Id, other.Id]);
        var arrow = await Arrow(parent.Id);
        if (arrow.Content?.ToString() != "▾") throw new Exception("Expanded arrow");
        arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!_collapsedHierarchyParents.SetEquals(new[] { parent.Id }) ||
            !Order().SequenceEqual(new[] { other.Id, parent.Id }) ||
            !SelectedIds().ToHashSet().SetEquals(new[] { parent.Id, other.Id }) ||
            SceneObjectCountText.Text != EditorLocalization.Format("HierarchyVisibleCount", 2, 5))
            throw new Exception("Fold did not map selection or hide subtree");
        arrow = await Arrow(parent.Id);
        if (arrow.Content?.ToString() != "▸") throw new Exception("Folded arrow stale");
        arrow.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_collapsedHierarchyParents.Count != 0 || Order().Length != 5) throw new Exception("Expand row");
        RefreshHierarchy(grandchild.Id);
        HierarchyCollapseAllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!_collapsedHierarchyParents.SetEquals(new[] { parent.Id, child.Id }) ||
            !Order().SequenceEqual(new[] { other.Id, parent.Id }) || _selectedEntityId != parent.Id ||
            HierarchyCollapseAllButton.IsEnabled || !HierarchyExpandAllButton.IsEnabled)
            throw new Exception("Collapse all selection mapping");
        SceneHierarchySearch.Text = "Grandchild"; await Task.Delay(30);
        if (!Order().SequenceEqual(new[] { grandchild.Id }) || !_collapsedHierarchyParents.SetEquals(new[] { parent.Id, child.Id }) ||
            HierarchyCollapseAllButton.IsEnabled || HierarchyExpandAllButton.IsEnabled)
            throw new Exception("Search did not ignore folds");
        SceneHierarchySearch.Text = ""; await Task.Delay(30);
        if (!Order().SequenceEqual(new[] { other.Id, parent.Id })) throw new Exception("Search cleared fold flags");
        RefreshHierarchy(grandchild.Id);
        if (_selectedEntityId != grandchild.Id || _collapsedHierarchyParents.Count != 0 || Order().Length != 5)
            throw new Exception("Selecting hidden descendant did not reveal ancestors");
        RefreshHierarchy(parent.Id); ToggleHierarchyCollapse(parent.Id);
        HierarchyTreeToggle.IsChecked = false;
        if (HierarchyCollapseActions.IsVisible || !Order().SequenceEqual(original.Reverse().Select(e => e.Id)))
            throw new Exception("Flat list affected by folds");
        HierarchyTreeToggle.IsChecked = true;
        if (!_collapsedHierarchyParents.Contains(parent.Id) || !Order().SequenceEqual(new[] { other.Id, parent.Id }))
            throw new Exception("Tree mode did not retain folds");
        if (!SelectHierarchyBranch() || Order().Length != 5 || SelectedIds().Length != 4 ||
            _collapsedHierarchyParents.Count != 0) throw new Exception("Complete branch selection did not reveal descendants");
        RefreshHierarchy(parent.Id); HierarchyCollapseAllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        HierarchyExpandAllButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_collapsedHierarchyParents.Count != 0 || Order().Length != 5 || _selectedEntityId != parent.Id ||
            !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || !_hiddenObjects.Contains(grandchild.Id) ||
            !_fixedObjects.Contains(grandchild.Id)) throw new Exception("Folds altered scene, undo or editor visibility");
        ToggleHierarchyCollapse(parent.Id);
        if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, "Another hierarchy scope")) ||
            _collapsedHierarchyParents.Count != 0 || HierarchyExpandAllButton.IsEnabled)
            throw new Exception("Folds leaked across scenes");
        HierarchyTreeToggle.IsChecked = false;
    }

    /// <summary>Immediate relatives can be selected in flat/tree views without changing locks or scene history.</summary>
    private async Task VerifyHierarchyRelativeSelectionAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy relatives");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, Guid? parent = null) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent }, new ForgeTransform2D(0, 0, 0, 1, 1));
        var parent = Make("Parent"); var child = Make("Child", parent.Id);
        var sibling = Make("Sibling", parent.Id); var grandchild = Make("Grandchild", child.Id);
        var other = Make("Other"); var otherChild = Make("Other child", other.Id);
        _currentScene = _currentScene! with { Entities = [parent, child, sibling, grandchild, other, otherChild] };
        RefreshHierarchy(parent.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Relative selection fixture save");
        ResetHistory(); RefreshHierarchy(parent.Id);
        var baseline = _currentScene;
        _hiddenObjects.Add(sibling.Id); _fixedObjects.Add(sibling.Id);
        HierarchyTreeToggle.IsChecked = true;
        ToggleHierarchyCollapse(parent.Id);
        if (!HierarchySelectChildrenButton.IsEnabled || HierarchySelectParentButton.IsEnabled)
            throw new Exception("Root navigation availability");
        SceneHierarchySearch.Text = "Parent"; await Task.Delay(30);
        HierarchySelectChildrenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!SelectedIds().ToHashSet().SetEquals(new[] { child.Id, sibling.Id }) ||
            !string.IsNullOrEmpty(SceneHierarchySearch.Text) || _collapsedHierarchyParents.Contains(parent.Id))
            throw new Exception("Children selection skipped hidden record or retained search/fold");
        if (!HierarchySelectParentButton.IsEnabled || !HierarchySelectChildrenButton.IsEnabled)
            throw new Exception("Mixed children navigation availability");
        HierarchySelectParentButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_selectedEntityId != parent.Id || HierarchySelectParentButton.IsEnabled)
            throw new Exception("Parent navigation did not deduplicate");
        NavigateSelection(-1);
        if (!SelectedIds().ToHashSet().SetEquals(new[] { child.Id, sibling.Id }))
            throw new Exception("Relative selection missing from selection history");
        HierarchySelectChildrenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_selectedEntityId != grandchild.Id || HierarchySelectChildrenButton.IsEnabled)
            throw new Exception("Direct child navigation included wrong depth");
        HierarchyTreeToggle.IsChecked = false;
        RefreshHierarchy(selectionIds: [child.Id, otherChild.Id, other.Id]);
        HierarchySelectParentButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!SelectedIds().ToHashSet().SetEquals(new[] { parent.Id, other.Id }))
            throw new Exception("Multiple parent selection in flat view");
        HierarchySelectChildrenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!SelectedIds().ToHashSet().SetEquals(new[] { child.Id, sibling.Id, otherChild.Id }) ||
            !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || !_hiddenObjects.Contains(sibling.Id) ||
            !_fixedObjects.Contains(sibling.Id)) throw new Exception("Relative selection changed scene, history or locks");
        RefreshHierarchy(otherChild.Id);
        if (SelectHierarchyRelatives(false) || _selectedEntityId != otherChild.Id) throw new Exception("Empty navigation changed selection");
    }

    /// <summary>Name, UUID and path filtering share the same selection and viewport semantics in the tree and flat list.</summary>
    private async Task VerifyHierarchyPathSearchAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Hierarchy path search");
        await ShowProjectAsync(project);
        ForgeSceneEntity Make(string name, Guid? parent = null) => ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = name, ParentId = parent }, new ForgeTransform2D(0, 0, 0, 1, 1));
        var a = Make("Сад"); var b = Make("Дом"); var child = Make("Кристалл", a.Id);
        var duplicate = Make("Кристалл", b.Id); var leaf = Make("Свет", child.Id);
        _currentScene = _currentScene! with { Entities = [a, b, child, duplicate, leaf] };
        RefreshHierarchy(a.Id);
        if (!await SaveCurrentAsync()) throw new Exception("Path search fixture save");
        ResetHistory(); RefreshHierarchy(a.Id);
        var baseline = _currentScene;
        HierarchyTreeToggle.IsChecked = true;
        ToggleHierarchyCollapse(a.Id);
        async Task Query(string query, params Guid[] expected)
        {
            SceneHierarchySearch.Text = query; await Task.Delay(35);
            if (!SceneHierarchyList.Items.Cast<ForgeSceneEntity>().Select(e => e.Id).ToHashSet().SetEquals(expected))
                throw new Exception("Hierarchy search mismatch: " + query);
        }
        await Query("кРиСтАлЛ", child.Id, duplicate.Id);
        await Query("путь:САД / кристалл", child.Id, leaf.Id);
        if (!_collapsedHierarchyParents.Contains(a.Id)) throw new Exception("Path search changed folds");
        await Query("path:дом/кристалл", duplicate.Id);
        await Query("uuid:" + child.Id.ToString("D").ToUpperInvariant(), child.Id);
        await Query("UUID:" + leaf.Id.ToString("N"), leaf.Id);
        await Query("uuid:zz", []);
        await Query("path:сад/пусто", []);
        await Query("дом", b.Id); // Plain names must not match descendants by ancestor name.
        HierarchyTreeToggle.IsChecked = false;
        await Query("path:САД/КРИСТАЛЛ/СВЕТ", leaf.Id);
        var matches = HierarchySearch2D.Create(_currentScene!.Entities, SceneHierarchySearch.Text!);
        if (!matches(leaf) || matches(child) || matches(duplicate)) throw new Exception("Shared viewport predicate mismatch");
        RefreshHierarchy(duplicate.Id);
        if (!string.IsNullOrEmpty(SceneHierarchySearch.Text) || _selectedEntityId != duplicate.Id ||
            !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Path filter navigation changed document");
    }

    /// <summary>Full editor CI proves linked instances remain playable from materialized data with their source absent.</summary>
    private async Task VerifyLinkedPrefabRuntimeAsync()
    {
        if (_currentScene is not { } scene) throw new Exception("Linked runtime fixture missing");
        var enabled = scene.Entities.Where(e => e.Enabled).Select(e => e.Id).ToHashSet();
        OnRunClick(this, new RoutedEventArgs());
        try
        {
            await Task.Delay(150);
            if (_runtimeService is null || !_runtimeService.CaptureSnapshot().Select(e => e.Id).ToHashSet().SetEquals(enabled))
                throw new Exception("Linked source availability affected the runtime snapshot");
        }
        finally { StopRuntime(); }
    }

    /// <summary>Exercise real multi-object transform editing with mixed values, atomic validation and a single undo.</summary>
    private async Task VerifyGroupTransformAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Group transform tools");
        await ShowProjectAsync(project);
        OnAddObjectClick(this, new RoutedEventArgs());
        Guid a = _selectedEntityId!.Value;
        OnAddObjectClick(this, new RoutedEventArgs());
        Guid b = _selectedEntityId!.Value;
        OnAddObjectClick(this, new RoutedEventArgs());
        Guid c = _selectedEntityId!.Value;
        var poseA = new ForgeTransform2D(123.456789, 11.123456, -5, 1, 0.7654321);
        var poseB = new ForgeTransform2D(-25.234567, 20.987654, 30, 8, 1.234567);
        var poseC = new ForgeTransform2D(50, -9, 15, 2, 1);
        var presentation = SceneSpritePresentation.Default with { OpacityPercent = 72 };
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e =>
            e.Id == a ? ForgeSceneTransform2D.Write(presentation.Write(e), poseA) :
            e.Id == b ? ForgeSceneTransform2D.Write(e, poseB) :
            e.Id == c ? ForgeSceneTransform2D.Write(e, poseC) : e).ToArray() };
        RefreshHierarchy(selectionIds: [a, b]);
        if (!await SaveCurrentAsync()) throw new Exception("Group transform fixture save");
        ResetHistory(); RefreshHierarchy(selectionIds: [a, b]);
        var baseline = _currentScene!;
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        ForgeTransform2D Pose(Guid id) => ForgeSceneTransform2D.Read(Entity(id));
        var unrelated = Entity(c);
        async Task WaitFor(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100; i++) { if (ready()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        async Task<GroupTransformWindow> Open()
        {
            GroupTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => OwnedWindows.OfType<GroupTransformWindow>().Any(w => w.IsVisible), "Group transform dialog not opened");
            return OwnedWindows.OfType<GroupTransformWindow>().Single(w => w.IsVisible);
        }
        T Find<T>(GroupTransformWindow dialog, string name) where T : Control =>
            dialog.GetLogicalDescendants().OfType<T>().Single(x => x.Name == name);
        async Task Apply(GroupTransformWindow dialog)
        {
            var action = Find<Button>(dialog, "GroupTransformApply");
            await WaitFor(() => action.IsEnabled, "Group transform apply was not enabled");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => !dialog.IsVisible && !_confirming, "Group transform dialog did not finish");
        }
        if (!GroupTransformButton.IsVisible || !GroupTransformButton.IsEnabled || !GroupTransformMenu.IsEnabled)
            throw new Exception("Group transform action not available");
        var dialog = await Open();
        var x = Find<TextBox>(dialog, "GroupTransformPositionX");
        var scaleX = Find<TextBox>(dialog, "GroupTransformScaleX");
        var rotation = Find<TextBox>(dialog, "GroupTransformRotation");
        var apply = Find<Button>(dialog, "GroupTransformApply");
        if (!string.IsNullOrEmpty(x.Text) || x.PlaceholderText != EditorLocalization.Get("GroupTransformMixed") || apply.IsEnabled)
            throw new Exception("Mixed values must never be treated as automatically edited fields");
        x.Text = "+=32";
        rotation.Text = "90/2";
        scaleX.Text = "*=2"; // a is valid, b would exceed the maximum scale.
        await WaitFor(() => apply.IsEnabled, "Group transform apply not enabled");
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !string.IsNullOrWhiteSpace(Find<TextBlock>(dialog, "GroupTransformError").Text), "Invalid group expression had no error");
        if (!dialog.IsVisible || !ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled)
            throw new Exception("Invalid member caused a partial group edit");
        scaleX.Text = "*=1,1";
        await Apply(dialog);
        var expectedA = poseA with { PositionX = poseA.PositionX + 32, RotationDegrees = 45, ScaleX = poseA.ScaleX * 1.1 };
        var expectedB = poseB with { PositionX = poseB.PositionX + 32, RotationDegrees = 45, ScaleX = poseB.ScaleX * 1.1 };
        if (Pose(a) != expectedA || Pose(b) != expectedB || Entity(c) != unrelated ||
            SceneSpritePresentation.Read(Entity(a)) != presentation || !SelectedIds().ToHashSet().SetEquals([a, b]))
            throw new Exception("Group transform lost precision, unrelated components or selection");
        var changed = _currentScene;
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || !RedoMenu.IsEnabled)
            throw new Exception("Group transformation must undo in one step");
        MoveHistory(true);
        if (!ReferenceEquals(changed, _currentScene) || Pose(a) != expectedA || Pose(b) != expectedB)
            throw new Exception("Group transformation redo");
        // Cancel and an accepted no-op must not create edits or consume the undo stack.
        dialog = await Open();
        Find<TextBox>(dialog, "GroupTransformPositionY").Text = "9999";
        Find<Button>(dialog, "GroupTransformCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitFor(() => !dialog.IsVisible && !_confirming, "Group transform cancel");
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Cancel changed group");
        dialog = await Open();
        Find<TextBox>(dialog, "GroupTransformPositionX").Text = "+=0";
        await Apply(dialog);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Group no-op changed scene");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Group cancel/no-op added history");
        MoveHistory(true);
        // Selection changes while a dialog is open must reject a delayed result.
        dialog = await Open();
        Find<TextBox>(dialog, "GroupTransformPositionX").Text = "0";
        RefreshHierarchy(selectionIds: [b, c]);
        await Apply(dialog);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Stale group dialog altered a different selection");
        RefreshHierarchy(a);
        OnViewStateClick(LockButton, new RoutedEventArgs());
        RefreshHierarchy(selectionIds: [a, b]);
        if (!GroupTransformButton.IsVisible || GroupTransformButton.IsEnabled || GroupTransformMenu.IsEnabled ||
            TryGroupEditTargets(out _, out _, out _)) throw new Exception("Locked member did not protect the group");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        if (!GroupTransformButton.IsEnabled || !await SaveCurrentAsync()) throw new Exception("Group transform unlock/save");
        await ShowProjectAsync(project);
        if (Pose(a) != expectedA || Pose(b) != expectedB || Pose(c) != poseC || GroupTransformButton.IsVisible || GroupTransformMenu.IsEnabled)
            throw new Exception("Group transform save/reopen or action state");
    }

    /// <summary>Exercise real transform copy/paste/reset menus in isolated scenes, including precision, undo, guards and project boundaries.</summary>
    private async Task VerifyInspectorTransformToolsAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Transform tools");
        await ShowProjectAsync(project);
        void SetPose(ForgeTransform2D pose)
        {
            TransformXInput.Text = pose.PositionX.ToString("R", CultureInfo.InvariantCulture);
            TransformYInput.Text = pose.PositionY.ToString("R", CultureInfo.InvariantCulture);
            TransformRotationInput.Text = pose.RotationDegrees.ToString("R", CultureInfo.InvariantCulture);
            TransformScaleXInput.Text = pose.ScaleX.ToString("R", CultureInfo.InvariantCulture);
            TransformScaleYInput.Text = pose.ScaleY.ToString("R", CultureInfo.InvariantCulture);
            ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        ForgeSceneEntity Entity(Guid id) => _currentScene!.Entities.Single(e => e.Id == id);
        ForgeTransform2D Pose(Guid id) => ForgeSceneTransform2D.Read(Entity(id));
        async Task Action(bool reset, InspectorTransformPart part)
        {
            var menu = BuildInspectorTransformMenu(reset) ?? throw new Exception("Transform menu not available");
            menu.Open(reset ? TransformResetButton : TransformPasteButton);
            await Task.Delay(30);
            if (!menu.IsOpen || menu.Items.Count != 4) throw new Exception("Transform menu did not open");
            menu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, part)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
        }
        var copied = new ForgeTransform2D(123.456789, -34.567891, 17.123456, 1.234567, 0.7654321);
        var target = new ForgeTransform2D(-90.1234, 45.6789, -35.6543, 0.8, 1.2);
        OnAddObjectClick(this, new RoutedEventArgs());
        Guid sourceId = _selectedEntityId!.Value;
        SetPose(copied);
        OnAddObjectClick(this, new RoutedEventArgs());
        Guid targetId = _selectedEntityId!.Value;
        SetPose(target);
        // Retain a real unrelated component and entity metadata when changing the transform.
        var presentation = SceneSpritePresentation.Default with { OpacityPercent = 72 };
        _currentScene = _currentScene! with { Entities = _currentScene!.Entities.Select(e => e.Id == targetId ? presentation.Write(e) : e).ToArray() };
        RefreshHierarchy(targetId);
        if (!await SaveCurrentAsync()) throw new Exception("Transform fixture save");
        ResetHistory();
        RefreshHierarchy(sourceId);
        var baseline = _currentScene!;
        var source = Entity(sourceId);
        var targetBefore = Entity(targetId);
        // An unapplied field edit and a rounded display cannot change the copied value.
        TransformXInput.Text = "9999";
        TransformCopyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_inspectorTransformClipboard?.Value != copied || UndoMenu.IsEnabled || !ReferenceEquals(baseline, _currentScene))
            throw new Exception("Copy uses authored precision and is not an edit");
        RefreshHierarchy(targetId);
        await Action(false, InspectorTransformPart.Rotation);
        var rotated = target with { RotationDegrees = copied.RotationDegrees };
        if (Pose(targetId) != rotated || Entity(sourceId) != source || SceneSpritePresentation.Read(Entity(targetId)) != presentation ||
            Entity(targetId).Name != targetBefore.Name || Entity(targetId).Id != targetId || !UndoMenu.IsEnabled)
            throw new Exception("Partial paste changed unrelated fields");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || !RedoMenu.IsEnabled) throw new Exception("Paste undo grouping");
        MoveHistory(true);
        if (Pose(targetId) != rotated) throw new Exception("Paste redo");
        var afterRotate = _currentScene;
        await Action(true, InspectorTransformPart.Scale);
        var unit = rotated with { ScaleX = 1, ScaleY = 1 };
        if (Pose(targetId) != unit) throw new Exception("Reset selected fields");
        MoveHistory(false);
        if (!ReferenceEquals(afterRotate, _currentScene)) throw new Exception("Reset undo grouping");
        await Action(false, InspectorTransformPart.All);
        if (Pose(targetId) != copied || SceneSpritePresentation.Read(Entity(targetId)) != presentation) throw new Exception("Full pose paste");
        var full = _currentScene;
        await Action(false, InspectorTransformPart.All);
        if (!ReferenceEquals(full, _currentScene)) throw new Exception("Identical paste must not create a scene");
        MoveHistory(false);
        if (!ReferenceEquals(afterRotate, _currentScene)) throw new Exception("Identical paste must not record undo");
        MoveHistory(true);
        var stale = BuildInspectorTransformMenu(true)!;
        RefreshHierarchy(sourceId);
        stale.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, InspectorTransformPart.All)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (!ReferenceEquals(full, _currentScene)) throw new Exception("Stale transform menu targeted a different object");
        RefreshHierarchy(targetId);
        OnViewStateClick(LockButton, new RoutedEventArgs());
        if (!TransformCopyButton.IsEnabled || TransformPasteButton.IsEnabled || TransformResetButton.IsEnabled ||
            BuildInspectorTransformMenu(true) is not null || BuildInspectorTransformMenu(false) is not null || !ReferenceEquals(full, _currentScene))
            throw new Exception("Locked transform write was available");
        OnViewStateClick(UnlockAll, new RoutedEventArgs());
        RefreshHierarchy(selectionIds: [sourceId, targetId]);
        if (TransformCopyButton.IsEnabled || TransformPasteButton.IsEnabled || TransformResetButton.IsEnabled || BuildInspectorTransformMenu(true) is not null)
            throw new Exception("Group must not silently edit one member");
        RefreshHierarchy(targetId);
        TransformScaleXInput.Text = "NaN";
        ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!ReferenceEquals(full, _currentScene)) throw new Exception("Invalid typed transform was applied");
        await Action(true, InspectorTransformPart.All);
        if (Pose(targetId) != ForgeTransform2D.Default || SceneSpritePresentation.Read(Entity(targetId)) != presentation)
            throw new Exception("Reset whole transform");
        MoveHistory(false);
        if (!ReferenceEquals(full, _currentScene) || !await SaveCurrentAsync()) throw new Exception("Full reset undo/save");
        // A project-scoped value survives scene changes, but never crosses project opening.
        if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, "Transform second"))) throw new Exception("Transform second scene");
        OnAddObjectClick(this, new RoutedEventArgs());
        var secondId = _selectedEntityId!.Value;
        var secondPose = Pose(secondId);
        await Action(false, InspectorTransformPart.Position);
        if (Pose(secondId) != (secondPose with { PositionX = copied.PositionX, PositionY = copied.PositionY }) || !await SaveCurrentAsync())
            throw new Exception("Same-project pose buffer");
        var other = await _projectService.CreateAsync(root.FullName, "Transform other project");
        await ShowProjectAsync(other);
        OnAddObjectClick(this, new RoutedEventArgs());
        if (_inspectorTransformClipboard is not null || TransformPasteButton.IsEnabled || BuildInspectorTransformMenu(false) is not null)
            throw new Exception("Transform buffer crossed project boundaries");
        if (!await SaveCurrentAsync()) throw new Exception("Other project save");
        // A separate fixture in a new project exercises numeric expressions through the real Apply button.
        Guid expressionId = _selectedEntityId!.Value;
        var precise = new ForgeTransform2D(123.456789, 0.123456, -17.234567, 1.25, 0.7654321);
        SetPose(precise);
        if (!await SaveCurrentAsync()) throw new Exception("Expression fixture save");
        ResetHistory();
        RefreshHierarchy(expressionId);
        var expressionBaseline = _currentScene;
        if (TransformScaleYInput.Text != "0.7654321") throw new Exception("Inspector truncated unedited numeric precision");
        TransformXInput.Text = "+=(2+3)*4";
        TransformYInput.Text = "-(2+3)*4";
        TransformRotationInput.Text = "90/2";
        TransformScaleXInput.Text = "*=1,5";
        ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var calculated = precise with { PositionX = precise.PositionX + 20, PositionY = -20, RotationDegrees = 45, ScaleX = 1.875 };
        if (Pose(expressionId) != calculated || TransformScaleYInput.Text != "0.7654321" ||
            TransformXInput.Text != calculated.PositionX.ToString("R", CultureInfo.InvariantCulture))
            throw new Exception("Numeric expressions were not evaluated atomically or lost precision");
        MoveHistory(false);
        if (!ReferenceEquals(expressionBaseline, _currentScene) || UndoMenu.IsEnabled || Pose(expressionId) != precise)
            throw new Exception("Numeric expression undo grouping");
        MoveHistory(true);
        var evaluated = _currentScene;
        TransformXInput.Text = "-=100";
        TransformScaleXInput.Text = "1/0";
        ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!ReferenceEquals(evaluated, _currentScene)) throw new Exception("Partial invalid expression edit");
        RefreshHierarchy(expressionId);
        TransformXInput.Text = "9999+2";
        ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!ReferenceEquals(evaluated, _currentScene)) throw new Exception("Expression exceeded authored position bounds");
        RefreshHierarchy(expressionId);
        TransformScaleXInput.Text = "*=10";
        ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!ReferenceEquals(evaluated, _currentScene)) throw new Exception("Expression exceeded authored scale bounds");
        RefreshHierarchy(expressionId);
        TransformXInput.Text = "+=0";
        ApplyTransformButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (!ReferenceEquals(evaluated, _currentScene) || TransformXInput.Text != calculated.PositionX.ToString("R", CultureInfo.InvariantCulture))
            throw new Exception("No-op expression should normalize display without editing");
        MoveHistory(false);
        if (!ReferenceEquals(expressionBaseline, _currentScene) || UndoMenu.IsEnabled) throw new Exception("Invalid or no-op expression recorded history");
        MoveHistory(true);
        if (Pose(expressionId) != calculated || !await SaveCurrentAsync()) throw new Exception("Expression redo/save");
        await ShowProjectAsync(other);
        if (Pose(expressionId) != calculated) throw new Exception("Calculated numbers did not persist");
    }

    /// <summary>Verify the real favorite editor, intersecting filters, optional cards and unchanged scene/history.</summary>
    private async Task VerifyInspectorFavoritesAsync()
    {
        var scene = _currentScene;
        var selection = _selectedEntityId;
        var dirty = HasChanges;
        var previous = InspectorWorkspacePreferences.FavoriteSections.Where(_openedParameters.IsFavorite).ToArray();
        var previousToggle = InspectorFavoritesOnly.IsChecked;
        var previousSearch = InspectorSearch.Text;
        Border Card(string key) => InspectorScrollViewer.GetLogicalDescendants().OfType<Border>().Single(c => c.Child is Expander section && Equals(section.Tag, key));
        static T Find<T>(Window window, string name) where T : Control => window.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);
        void Only(bool active)
        {
            InspectorFavoritesOnly.IsChecked = active;
            OnInspectorFavoritesOnlyClick(this, new RoutedEventArgs());
        }
        try
        {
            var cardKeys = InspectorScrollViewer.GetLogicalDescendants().OfType<Border>()
                .Select(card => card.Child).OfType<Expander>().Select(section => section.Tag).OfType<string>().ToHashSet(StringComparer.Ordinal);
            if (!cardKeys.SetEquals(InspectorWorkspacePreferences.FavoriteSections)) throw new Exception("Favorite section catalog mismatch");
            InspectorSearch.Text = "";
            _openedParameters.SetFavorites([]);
            Only(true);
            if (!InspectorSearchStatus.IsVisible || InspectorSearchStatus.Text != EditorLocalization.Get("InspectorFavoritesEmpty") || Card("HeadingObject").IsVisible)
                throw new Exception("Empty favorites filter");
            var cancel = BuildInspectorFavoritesDialog();
            cancel.Show();
            Find<CheckBox>(cancel, "Favorite_HeadingTransform").IsChecked = true;
            Find<Button>(cancel, "InspectorFavoritesCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (_openedParameters.IsFavorite("HeadingTransform")) throw new Exception("Cancelled favorites changed preferences");
            var dialog = BuildInspectorFavoritesDialog();
            dialog.Show();
            Find<CheckBox>(dialog, "Favorite_HeadingTransform").IsChecked = true;
            Find<CheckBox>(dialog, "Favorite_LightHeading").IsChecked = true;
            Find<Button>(dialog, "InspectorFavoritesSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!Card("HeadingTransform").IsVisible || Card("HeadingObject").IsVisible || Card("LightHeading").IsVisible ||
                !AddParameter.IsEnabled || !InspectorScrollViewer.ContextMenu!.Items.OfType<MenuItem>()
                    .Any(item => Equals(item.Header, EditorLocalization.Get("LightHeading"))))
                throw new Exception("Favorites do not filter configured and optional sections");
            InspectorSearch.Text = "HeadingObject";
            await Task.Delay(60);
            if (!InspectorSearchStatus.IsVisible || Card("HeadingObject").IsVisible || Card("HeadingTransform").IsVisible || AddParameter.IsEnabled)
                throw new Exception("Favorites/search intersection");
            InspectorSearch.Text = "LightHeading";
            await Task.Delay(60);
            if (!InspectorSearchStatus.IsVisible || !AddParameter.IsEnabled || Card("LightHeading").IsVisible)
                throw new Exception("Favorite optional section search");
            ClearInspectorSearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (!Card("HeadingTransform").IsVisible || Card("HeadingObject").IsVisible)
                throw new Exception("Clear search must keep favorites mode");
            Only(false);
            if (!Card("HeadingObject").IsVisible || !Card("HeadingTransform").IsVisible || Card("LightHeading").IsVisible)
                throw new Exception("Turning off favorites must restore all active sections");
            var clear = BuildInspectorFavoritesDialog();
            clear.Show();
            if (Find<CheckBox>(clear, "Favorite_HeadingTransform").IsChecked != true)
                throw new Exception("Favorite selection was not retained");
            Find<Button>(clear, "InspectorFavoritesClear").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find<Button>(clear, "InspectorFavoritesCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!_openedParameters.IsFavorite("HeadingTransform")) throw new Exception("Clear without save changed favorites");
            if (!ReferenceEquals(scene, _currentScene) || selection != _selectedEntityId || dirty != HasChanges)
                throw new Exception("Favorites changed scene/history");
        }
        finally
        {
            _openedParameters.SetFavorites(previous);
            InspectorSearch.Text = previousSearch;
            InspectorFavoritesOnly.IsChecked = previousToggle;
            OnInspectorFavoritesOnlyClick(this, new RoutedEventArgs());
        }
    }

    /// <summary>Exercise real settings controls, both dock positions, splitter sizes, focus, cancellation and profile restoration.</summary>
    private async Task VerifyWorkspaceDockingAsync()
    {
        var saved = CapturePanels();
        var scene = _currentScene;
        var selection = _selectedEntityId;
        var hasChanges = HasChanges;
        var columns = EditorLayoutGrid.ColumnDefinitions;
        var rows = EditorLayoutGrid.RowDefinitions;
        static T Find<T>(Window window, string name) where T : Control => window.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);
        void VerifyPlacement(bool swap, bool full)
        {
            int hierarchy = swap ? 4 : 0, inspector = swap ? 0 : 4;
            if (Grid.GetColumn(ProjectHierarchyPanel) != hierarchy || Grid.GetColumn(InspectorScrollViewer) != inspector ||
                Grid.GetRowSpan(ProjectHierarchyPanel) != (full ? 1 : 3) ||
                Grid.GetRowSpan(swap ? RightGrip : LeftGrip) != (full ? 1 : 3) ||
                Grid.GetRowSpan(swap ? LeftGrip : RightGrip) != 1 ||
                Grid.GetColumn(OutputPanelBorder) != (full || swap ? 0 : 2) ||
                Grid.GetColumn(OutputGrip) != Grid.GetColumn(OutputPanelBorder) ||
                Grid.GetColumnSpan(OutputPanelBorder) != (full ? 5 : 3) ||
                Grid.GetColumnSpan(OutputGrip) != Grid.GetColumnSpan(OutputPanelBorder))
                throw new Exception("Workspace dock geometry");
        }
        try
        {
            var initial = saved with { Left = 280, Right = 320, Bottom = 180, Hierarchy = true, Inspector = true,
                Output = true, SwapSides = false, OutputAcrossWidth = false };
            ApplyPanelProfile(initial);
            var cancelled = BuildWorkspaceSettingsDialog();
            cancelled.Show();
            Find<CheckBox>(cancelled, "WorkspaceSwapSides").IsChecked = true;
            Find<CheckBox>(cancelled, "WorkspaceOutputAcrossWidth").IsChecked = true;
            Find<Button>(cancelled, "WorkspaceCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (CapturePanels() != initial) throw new Exception("Cancelled workspace docking changed layout");
            VerifyPlacement(false, false);
            var settings = BuildWorkspaceSettingsDialog();
            settings.Show();
            Find<CheckBox>(settings, "WorkspaceSwapSides").IsChecked = true;
            Find<CheckBox>(settings, "WorkspaceOutputAcrossWidth").IsChecked = true;
            Find<Button>(settings, "WorkspaceSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var swapped = initial with { SwapSides = true, OutputAcrossWidth = true };
            await Task.Delay(60);
            VerifyPlacement(true, true);
            if (CapturePanels() != swapped || columns[0].Width.Value != swapped.Right || columns[4].Width.Value != swapped.Left ||
                ProjectHierarchyPanel.Bounds.Width <= 0 || InspectorScrollViewer.Bounds.Width <= 0 ||
                OutputPanelBorder.Bounds.Width <= SceneCanvas.Bounds.Width)
                throw new Exception("Logical panel widths/full console");
            columns[4].Width = new GridLength(305);
            columns[0].Width = new GridLength(335);
            rows[2].Height = new GridLength(205);
            swapped = swapped with { Left = 305, Right = 335, Bottom = 205 };
            if (CapturePanels() != swapped) throw new Exception("Swapped splitter capture");
            OnFocusSceneClick(this, new RoutedEventArgs());
            if (LeftGrip.IsVisible || RightGrip.IsVisible || OutputGrip.IsVisible || CapturePanels() != swapped)
                throw new Exception("Focus changed dock placement");
            OnFocusSceneClick(this, new RoutedEventArgs());
            if (CapturePanels() != swapped) throw new Exception("Focus did not restore swapped docks");
            VerifyPlacement(true, true);
            // Built-in workspace profile operations keep actual dock placement, including hidden panes.
            var hidden = swapped with { Hierarchy = false };
            ApplyPanelProfile(hidden);
            if (RightGrip.IsVisible || !LeftGrip.IsVisible || columns[4].Width.Value != 0 || CapturePanels() != hidden)
                throw new Exception("Hidden swapped hierarchy");
            ApplyPanelProfile(swapped);
            FilterPalette(PaletteCommands(), "console dock output width").Single().Execute();
            swapped = swapped with { OutputAcrossWidth = false };
            VerifyPlacement(true, false);
            if (CapturePanels() != swapped) throw new Exception("Console docking quick command");
            FilterPalette(PaletteCommands(), "dock swap side panels").Single().Execute();
            VerifyPlacement(false, false);
            if (CapturePanels() != (swapped with { SwapSides = false })) throw new Exception("Swap quick command");
            ApplyPanelProfile(swapped);
            OnResetPanels(this, new RoutedEventArgs());
            VerifyPlacement(false, false);
            if (CapturePanels().SwapSides || CapturePanels().OutputAcrossWidth) throw new Exception("Reset docking");
            if (!ReferenceEquals(scene, _currentScene) || selection != _selectedEntityId || HasChanges != hasChanges)
                throw new Exception("Workspace docking authored scene content");
        }
        finally { ApplyPanelProfile(saved); }
    }

    /// <summary>Exercise a real non-modal resource browser: authoring, repeat opens, live refresh, navigation and project isolation.</summary>
    private async Task VerifyFloatingResourceBrowserAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Floating resource tools");
        await ShowProjectAsync(project);
        var originalSceneId = _currentScene!.SceneId;
        const string asset = "Assets/Sprites/floating-test.png";
        var file = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, asset);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var input = Avalonia.Platform.AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")))
        using (var output = File.Create(file)) input.CopyTo(output);
        async Task WaitFor(Func<bool> ready, string error)
        {
            for (int i = 0; i < 100; i++) { if (ready()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        try
        {
            OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
            var window = _floatingResourceBrowser ?? throw new Exception("Floating catalog was not created");
            T Find<T>(string name) where T : Control => window.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);
            var list = Find<ListBox>("ResourceResults");
            var refresh = Find<Button>("ResourceRefresh");
            var search = Find<TextBox>("ResourceSearch");
            var open = Find<Button>("ResourceOpen");
            await WaitFor(() => refresh.IsEnabled && list.Items.Count != 0, "Floating catalog initial refresh");
            if (!window.IsVisible || window.IsDialog || !IsEnabled) throw new Exception("Floating catalog blocked the main window");
            OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
            OnResourceBrowserClick(this, new RoutedEventArgs());
            if (!ReferenceEquals(window, _floatingResourceBrowser) || OwnedWindows.OfType<ResourceBrowserWindow>().Count() != 1)
                throw new Exception("Floating catalog duplicate instance");
            // Another editor action remains available while the catalog is open.
            int before = _currentScene!.Entities.Length;
            OnAddObjectClick(this, new RoutedEventArgs());
            if (_currentScene.Entities.Length != before + 1 || !window.IsVisible) throw new Exception("Authoring blocked by catalog");
            var selected = _selectedEntityId;
            var scene = _currentScene;
            search.Text = "floating-test";
            await WaitFor(() => list.Items.Count == 1, "Floating catalog sprite search");
            list.SelectedIndex = 0;
            await WaitFor(() => open.IsEnabled && Find<Image>("ResourcePreview").Source is not null, "Floating catalog sprite preview");
            var entry = (ProjectResourceEntry)list.SelectedItem!;
            open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!window.IsVisible || !ReferenceEquals(window, _floatingResourceBrowser) ||
                SpriteAssetsList.SelectedItem is not SpriteAssetEntry selectedSprite || selectedSprite.AssetPath != asset ||
                !ReferenceEquals(scene, _currentScene) || selected != _selectedEntityId)
                throw new Exception("Floating catalog sprite reveal must not edit or close");
            // Guard against launching a second tool while a modal window is active.
            var blocking = new Window { Width = 160, Height = 120, Title = "Resource modal guard" };
            var modal = blocking.ShowDialog(this);
            await Task.Delay(30);
            if (CanUseResources()) throw new Exception("Floating catalog navigation allowed during a modal dialog");
            blocking.Close();
            await modal;
            if (!await SaveCurrentAsync()) throw new Exception("Floating catalog fixture save");
            if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, "Floating second scene")))
                throw new Exception("Floating catalog scene switch");
            if (!window.IsVisible || _currentScene?.SceneId == originalSceneId) throw new Exception("Floating catalog must survive ordinary scene switching");
            search.Text = "Floating second scene";
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => refresh.IsEnabled && list.Items.OfType<ProjectResourceEntry>().Any(e => e.Identity == _currentScene?.SceneId),
                "Floating catalog did not refresh current scene metadata");
            list.SelectedItem = list.Items.OfType<ProjectResourceEntry>().Single(e => e.Kind == ProjectResourceKind.Scene && e.Identity == _currentScene?.SceneId);
            await WaitFor(() => open.IsEnabled, "Floating scene navigation unavailable");
            open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (_floatingResourceBrowser is not null || window.IsVisible) throw new Exception("Floating catalog did not close before scene navigation");
            OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
            var replacement = _floatingResourceBrowser ?? throw new Exception("Floating catalog reopen for project transition");
            await ShowProjectAsync(project);
            if (_floatingResourceBrowser is not null || replacement.IsVisible) throw new Exception("Floating catalog survived project replacement");
            ActivateFloatingResourceAsync(window, entry);
            if (_floatingResourceBrowser is not null) throw new Exception("Stale floating callback reopened catalog");
            OnFloatingResourceBrowserClick(this, new RoutedEventArgs());
            var reopened = _floatingResourceBrowser ?? throw new Exception("Floating catalog could not be reopened");
            if (ReferenceEquals(reopened, window)) throw new Exception("Closed floating instance reused");
            CloseFloatingResourceBrowser();
            if (_floatingResourceBrowser is not null || reopened.IsVisible) throw new Exception("Floating catalog did not close");
        }
        finally { CloseFloatingResourceBrowser(); }
    }

    /// <summary>Exercise the real unified catalog, search, preview and navigation without authoring edits.</summary>
    private async Task VerifyResourceBrowserAsync(ForgeProjectManifest project, string asset)
    {
        var scene = _currentScene;
        var selection = _selectedEntityId;
        var panels = CapturePanels();
        var root = Path.GetDirectoryName(project.ProjectFilePath)!;
        var audioPath = Path.Combine(root, "Assets", "Audio", "resource-smoke.wav");
        var graphFolder = Path.Combine(root, "Scripts", "Logic");
        var orphanId = Guid.NewGuid();
        var graphPath = Path.Combine(graphFolder, orphanId.ToString("N") + ".forgeGraph");
        Directory.CreateDirectory(Path.GetDirectoryName(audioPath)!);
        Directory.CreateDirectory(graphFolder);
        File.WriteAllText(audioPath, "catalog does not decode WAVs");
        File.WriteAllText(graphPath, "orphan");
        try
        {
            var dialog = BuildResourceBrowser(project);
            var result = dialog.ShowDialog<ProjectResourceEntry?>(this);
            T Find<T>(string name) where T : Control => dialog.GetLogicalDescendants().OfType<T>().Single(c => c.Name == name);
            var list = Find<ListBox>("ResourceResults");
            var search = Find<TextBox>("ResourceSearch");
            var category = Find<ComboBox>("ResourceCategory");
            var open = Find<Button>("ResourceOpen");
            var refresh = Find<Button>("ResourceRefresh");
            async Task WaitFor(Func<bool> ready, string error)
            {
                for (int i=0; i<100; i++)
                { if (ready()) return; await Task.Delay(20); }
                throw new Exception(error);
            }
            await WaitFor(() => refresh.IsEnabled && list.Items.Count != 0, "Resource browser refresh timeout");
            if (!list.Items.OfType<ProjectResourceEntry>().Any(e => e.RelativePath == asset) ||
                !list.Items.OfType<ProjectResourceEntry>().Any(e => e.Kind == ProjectResourceKind.Audio) ||
                !list.Items.OfType<ProjectResourceEntry>().Any(e => e.Kind == ProjectResourceKind.Scene))
                throw new Exception("Unified catalog missing entries");
            search.Text = orphanId.ToString("N");
            await WaitFor(() => list.Items.Count == 1 && list.Items.OfType<ProjectResourceEntry>().Single().Identity == orphanId,
                "Graph path lookup");
            list.SelectedIndex = 0;
            await WaitFor(() => Find<TextBlock>("ResourceDetails").Text?.Contains(orphanId.ToString("N")) == true,
                "Orphan graph details");
            if (open.IsEnabled) throw new Exception("Orphan graph must not open");
            search.Text = "resource-smoke";
            await WaitFor(() => list.Items.Count == 1 && list.Items.OfType<ProjectResourceEntry>().Single().Kind == ProjectResourceKind.Audio,
                "Audio metadata lookup");
            list.SelectedIndex = 0;
            await WaitFor(() => open.IsEnabled, "Audio metadata result");
            File.Delete(audioPath);
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitFor(() => refresh.IsEnabled && list.Items.Count == 0 && !open.IsEnabled,
                "Removed resource remained selected");
            search.Text = Path.GetFileName(asset).ToUpperInvariant();
            category.SelectedIndex = 1; // Sprites
            await WaitFor(() => list.Items.Count == 1 && list.Items.OfType<ProjectResourceEntry>().Single().RelativePath == asset,
                "Sprite category search");
            var entry = list.Items.OfType<ProjectResourceEntry>().Single();
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Down });
            await WaitFor(() => open.IsEnabled && Find<Image>("ResourcePreview").Source is not null,
                "Unified resource sprite preview");
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Enter });
            if (await result.WaitAsync(TimeSpan.FromSeconds(5)) != entry) throw new Exception("Unified browser returned wrong entry");
            ApplyPanelProfile(panels with { Hierarchy = false });
            await NavigateResourceAsync(project, entry);
            if (!ProjectHierarchyPanel.IsVisible || SpriteAssetsList.SelectedItem is not SpriteAssetEntry selected ||
                selected.AssetPath != asset || !ReferenceEquals(scene, _currentScene) || selection != _selectedEntityId)
                throw new Exception("Resource navigation must select the existing library without changing the scene");
        }
        finally
        {
            ApplyPanelProfile(panels);
            if (File.Exists(audioPath)) File.Delete(audioPath);
            if (File.Exists(graphPath)) File.Delete(graphPath);
        }
    }

    /// <summary>Exercises the selected resource preview, filename filter, refresh and one-click placement.</summary>
    private async Task VerifySpriteBrowserAsync(string asset, string target)
    {
        var before = _currentScene!;
        var selection = _selectedEntityId;
        if (_assetPreviewBitmap is null || SpriteAssetPreview.Source is null || !PlaceSpriteButton.IsEnabled)
            throw new Exception("Selected asset preview");
        SpriteAssetSearch.Text = "TEST";
        await Task.Delay(100);
        if (SpriteAssetsList.Items.Count != 1 || _assetPreviewBitmap is null || _selectedEntityId != selection)
            throw new Exception("Sprite filter match");
        SpriteAssetSearch.Text = "no-matching-file";
        await Task.Delay(100);
        if (SpriteAssetsList.Items.Count != 0 || AssignSpriteButton.IsEnabled || PlaceSpriteButton.IsEnabled ||
            SpriteAssetPreview.Source is not null || !ReferenceEquals(before, _currentScene))
            throw new Exception("Sprite filter should not change scene");
        RefreshSpriteAssets(asset);
        await Task.Delay(100);
        if (!string.IsNullOrEmpty(SpriteAssetSearch.Text) || !PlaceSpriteButton.IsEnabled)
            throw new Exception("Revealing imported asset");
        var broken = Path.Combine(Path.GetDirectoryName(target)!, "broken.png");
        File.WriteAllText(broken, "not a PNG");
        RefreshSpriteAssets("Assets/Sprites/broken.png");
        if (AssignSpriteButton.IsEnabled || PlaceSpriteButton.IsEnabled || _assetPreviewBitmap is not null)
            throw new Exception("Corrupt image cannot be placed");
        File.Copy(target, broken, true);
        OnRefreshSpriteAssetsClick(this, new RoutedEventArgs());
        if (!AssignSpriteButton.IsEnabled || _assetPreviewBitmap is null)
            throw new Exception("Refresh repaired image");
        File.Delete(broken);
        RefreshSpriteAssets(asset);
        OnPlaceSpriteClick(this, new RoutedEventArgs());
        if (_placementAsset != asset || !SpritePlacementHint.IsVisible) throw new Exception("Placement arm");
        OnPlaceSpriteClick(this, new RoutedEventArgs());
        if (_placementAsset is not null || SpritePlacementHint.IsVisible || !ReferenceEquals(before, _currentScene))
            throw new Exception("Placement cancel");
        var zoom = _cameraZoom;
        var offset = _cameraOffset;
        _cameraZoom = 2;
        _cameraOffset = new Point(35, -20);
        OnPlaceSpriteClick(this, new RoutedEventArgs());
        var point = ScreenCenter(new ForgeTransform2D(35, -18, 0, 1, 1));
        UpdatePlacementGhost(point, true);
        var center = ScreenCenter(new ForgeTransform2D(32, -16, 0, 1, 1));
        if (_ghost is null || _ghost.IsHitTestVisible || !ReferenceEquals(before, _currentScene) ||
            Math.Abs(Avalonia.Controls.Canvas.GetLeft(_ghost) + _ghost.Width / 2 - center.X) > 0.001 ||
            Math.Abs(Avalonia.Controls.Canvas.GetTop(_ghost) + _ghost.Height / 2 - center.Y) > 0.001)
            throw new Exception("Placement ghost");
        if (!TryPlaceSprite(point, true)) throw new Exception("Placement click not consumed");
        var placed = _currentScene!.Entities[^1];
        var transform = ForgeSceneTransform2D.Read(placed);
        if (_currentScene.Entities.Length != before.Entities.Length + 1 || _selectedEntityId != placed.Id ||
            placed.Id == selection || transform.PositionX != 32 || transform.PositionY != -16 ||
            ForgeSceneSprite2D.ReadAssetPath(placed) != asset || _placementAsset is not null ||
            SpritePlacementHint.IsVisible || TryPlaceSprite(point, false))
            throw new Exception("Placement world coordinates / one shot");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene) || _selectedEntityId != selection)
            throw new Exception("Undo placement");
        MoveHistory(true);
        if (_currentScene!.Entities[^1].Id != placed.Id) throw new Exception("Redo placement");
        MoveHistory(false);
        OnPlaceSpriteClick(this, new RoutedEventArgs());
        if (!TryPlaceSprite(point, true, true) || _ghost is null || _placementAsset != asset)
            throw new Exception("Repeated placement");
        var firstCopy = _currentScene!.Entities[^1].Id;
        if (!TryPlaceSprite(center, false) || _ghost is not null || _currentScene!.Entities[^1].Id == firstCopy)
            throw new Exception("Finish placement series");
        MoveHistory(false);
        if (_currentScene!.Entities[^1].Id != firstCopy) throw new Exception("Undo second copy");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Undo first copy");

        // Rectangle stamp uses the camera-correct grid and one atomic undo, including reversed corners.
        var stampGrid = _gridStep;
        _gridStep = 64;
        var a = ScreenCenter(new ForgeTransform2D(640, 640, 0, 1, 1));
        var b = ScreenCenter(new ForgeTransform2D(512, 576, 0, 1, 1));
        if (!StampSpriteButton.IsEnabled || !StampColliderInput.IsEnabled) throw new Exception("Stamp tool unavailable");
        StampColliderInput.IsChecked = true;
        OnStampSpriteClick(this, new RoutedEventArgs());
        if (!TryPlaceSprite(a, false) || !_stampMode || _stampStart is null ||
            !ReferenceEquals(before, _currentScene)) throw new Exception("Stamp first corner");
        UpdatePlacementGhost(b, false);
        if (_ghost is null || _ghost.IsHitTestVisible ||
            Math.Abs(_ghost.Width - 192 * _cameraZoom) > 0.001 ||
            Math.Abs(_ghost.Height - 128 * _cameraZoom) > 0.001)
            throw new Exception("Stamp rectangle preview");
        var over = ScreenCenter(new ForgeTransform2D(-3200, -3200, 0, 1, 1));
        if (!TryPlaceSprite(over, false) || !ReferenceEquals(before, _currentScene) || !_stampMode)
            throw new Exception("Stamp size limit");
        if (!TryPlaceSprite(b, false) || _stampMode || _stampStart is not null || _ghost is not null)
            throw new Exception("Stamp commit");
        var stamped = _currentScene!.Entities.Skip(before.Entities.Length).ToArray();
        var positions = stamped.Select(ForgeSceneTransform2D.Read).ToArray();
        if (stamped.Length != 6 || stamped.Select(entity => entity.Id).Distinct().Count() != 6 ||
            stamped.Any(entity => ForgeSceneSprite2D.ReadAssetPath(entity) != asset ||
                SceneBox2D.Read(entity) is not { Dynamic: false, IsTrigger: false }) ||
            positions[0].PositionX != 512 || positions[0].PositionY != 576 ||
            positions[^1].PositionX != 640 || positions[^1].PositionY != 640 ||
            positions.Any(t => t.ScaleX != t.ScaleY || t.ScaleX <= 0 || t.ScaleX > 1) ||
            SelectedIds().Length != 6) throw new Exception("Stamp rows, scale or selection");
        var stampedScene = _currentScene;
        OnStampSpriteClick(this, new RoutedEventArgs());
        TryPlaceSprite(a, false);
        TryPlaceSprite(b, false);
        if (!ReferenceEquals(stampedScene, _currentScene)) throw new Exception("Stamp duplicates modified scene");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Stamp undo");
        MoveHistory(true);
        if (!ReferenceEquals(stampedScene, _currentScene)) throw new Exception("Stamp redo");
        MoveHistory(false);
        OnStampSpriteClick(this, new RoutedEventArgs());
        TryPlaceSprite(a, false);
        CancelSpritePlacement();
        if (!ReferenceEquals(before, _currentScene) || _stampMode || _stampStart is not null)
            throw new Exception("Stamp cancel");
        // A brush keeps its draft separate, bridges rapid pointer moves and commits one undoable edit.
        if (!PaintSpriteButton.IsEnabled) throw new Exception("Brush unavailable");
        OnPaintSpriteClick(this, new RoutedEventArgs());
        var brushA = ScreenCenter(new ForgeTransform2D(640, 640, 0, 1, 1));
        var brushB = ScreenCenter(new ForgeTransform2D(896, 640, 0, 1, 1));
        var brushC = ScreenCenter(new ForgeTransform2D(896, 768, 0, 1, 1));
        if (!_brushMode || !BeginBrushStroke(brushA)) throw new Exception("Brush start");
        ExtendBrushStroke(brushB);
        ExtendBrushStroke(brushA);
        ExtendBrushStroke(brushB);
        ExtendBrushStroke(brushC);
        if (!ReferenceEquals(before, _currentScene) || _brushStroke?.Cells.Count != 7 ||
            _brushOverlay?.Children.Count != 7 || _brushOverlay.IsHitTestVisible)
            throw new Exception("Brush draft and interpolation");
        await FinishBrushStrokeAsync(brushC);
        var painted = _currentScene!.Entities.Skip(before.Entities.Length).ToArray();
        if (painted.Length != 7 || SelectedIds().Length != 7 || !_brushMode ||
            _brushStroke is not null || _brushOverlay is not null ||
            painted.Any(entity => ForgeSceneSprite2D.ReadAssetPath(entity) != asset ||
                SceneBox2D.Read(entity) is not { Dynamic: false, IsTrigger: false }) ||
            painted.Select(ForgeSceneTransform2D.Read).Select(t => (t.PositionX, t.PositionY)).Distinct().Count() != 7)
            throw new Exception("Brush commit, collider or repeat");
        var paintedScene = _currentScene;
        if (!BeginBrushStroke(brushA)) throw new Exception("Brush repeat start");
        ExtendBrushStroke(brushB);
        await FinishBrushStrokeAsync(brushB);
        if (!ReferenceEquals(paintedScene, _currentScene)) throw new Exception("Brush duplicate cells");
        if (!BeginBrushStroke(brushA)) throw new Exception("Brush overflow start");
        ExtendBrushStroke(ScreenCenter(new ForgeTransform2D(-10000, 640, 0, 1, 1)));
        ExtendBrushStroke(ScreenCenter(new ForgeTransform2D(10000, 640, 0, 1, 1)));
        if (_brushStroke?.Exceeded != true) throw new Exception("Brush overflow");
        await FinishBrushStrokeAsync(brushC);
        if (!ReferenceEquals(paintedScene, _currentScene)) throw new Exception("Brush partial overflow commit");
        if (!BeginBrushStroke(brushA)) throw new Exception("Brush cancel start");
        ExtendBrushStroke(brushC);
        CancelSpritePlacement();
        if (!ReferenceEquals(paintedScene, _currentScene) || _brushMode || _brushStroke is not null ||
            _brushOverlay is not null) throw new Exception("Brush cancellation");
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Brush undo");
        MoveHistory(true);
        if (!ReferenceEquals(paintedScene, _currentScene)) throw new Exception("Brush redo");

        // A fitted-sprite eraser respects editor guards, graph targets, hierarchy and special scene roles.
        var geometry = GridSpriteGeometry.Fit(_assetPreviewBitmap!.PixelSize.Width, _assetPreviewBitmap.PixelSize.Height, _gridStep);
        var allCells = painted.Select(ForgeSceneTransform2D.Read)
            .Select(t => ((int)(t.PositionX / _gridStep), (int)(t.PositionY / _gridStep))).ToArray();
        var withRoles = new SceneCamera(painted[5].Id, 1).Write(new ScenePlayer(painted[6].Id, 180).Write(paintedScene));
        var guarded = GridErasePolicy.Select(withRoles, asset, _gridStep, geometry, allCells,
            new HashSet<Guid> { painted[0].Id, painted[1].Id, painted[2].Id });
        if (!guarded.SetEquals(new[] { painted[3].Id, painted[4].Id })) throw new Exception("Eraser roles policy");
        var child = CreateSceneEntity("Child") with { ParentId = painted[3].Id };
        var hierarchy = paintedScene with { Entities = paintedScene.Entities.Append(child).ToArray() };
        if (GridErasePolicy.Select(hierarchy, asset, _gridStep, geometry, allCells, new HashSet<Guid>()).Contains(painted[3].Id))
            throw new Exception("Eraser parent protection");
        var modified = SceneBox2D.Write(painted[4], SceneBox2D.Read(painted[4])!.Value with { OffsetX = 4 });
        var custom = paintedScene with { Entities = paintedScene.Entities.Select(item => item.Id == modified.Id ? modified : item).ToArray() };
        if (GridErasePolicy.Select(custom, asset, _gridStep, geometry, allCells, new HashSet<Guid>()).Contains(modified.Id))
            throw new Exception("Eraser modified collider protection");

        var project = _currentProject!;
        var graphPath = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, ProjectService.SceneGraphRelative(paintedScene.SceneId));
        if (File.Exists(graphPath)) throw new Exception("Eraser test requires disposable unused graph path");
        var logic = SceneGraphDraft.Create("Eraser reference", ProjectService.GraphTriggers(paintedScene),
            sceneEntities: ProjectService.GraphEntities(paintedScene));
        var message = logic.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = logic.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var hide = logic.AddNode(GraphNodeTypes.SetVisible, 150, 100);
        logic.SetProperties(hide, "", painted[2].Id, 0, visible: false);
        logic.Disconnect(message, "out");
        logic.Connect(message, "out", hide);
        logic.Connect(hide, "out", end);
        await ProjectService.SaveSceneGraphAsync(project, paintedScene, logic.Document, null);
        var graphBytes = File.ReadAllBytes(graphPath);
        var spriteBytes = File.ReadAllBytes(target);
        try
        {
            _hiddenObjects.Add(painted[0].Id);
            _fixedObjects.Add(painted[1].Id);
            if (!EraseSpriteButton.IsEnabled) throw new Exception("Eraser unavailable");
            OnEraseSpriteClick(this, new RoutedEventArgs());
            if (!_eraseMode || !BeginBrushStroke(brushA)) throw new Exception("Eraser start");
            ExtendBrushStroke(brushB);
            if (!ReferenceEquals(paintedScene, _currentScene)) throw new Exception("Eraser draft mutated scene");
            await FinishBrushStrokeAsync(brushB);
            var erasedScene = _currentScene!;
            if (erasedScene.Entities.Length != paintedScene.Entities.Length - 2 || !_eraseMode ||
                erasedScene.Entities.Any(e => e.Id == painted[3].Id || e.Id == painted[4].Id) ||
                !painted.Take(3).All(e => erasedScene.Entities.Any(item => item.Id == e.Id)) ||
                !File.ReadAllBytes(target).SequenceEqual(spriteBytes) || !File.ReadAllBytes(graphPath).SequenceEqual(graphBytes))
                throw new Exception("Eraser protected or removed wrong objects");
            // Corrupt graph source makes further erasure fail closed without modifying the scene.
            File.WriteAllText(graphPath, "invalid graph");
            if (!BeginBrushStroke(brushB)) throw new Exception("Eraser repeat");
            await FinishBrushStrokeAsync(brushC);
            if (!ReferenceEquals(erasedScene, _currentScene)) throw new Exception("Eraser ignored unreadable graph");
            CancelSpritePlacement();
            MoveHistory(false);
            if (!ReferenceEquals(paintedScene, _currentScene)) throw new Exception("Eraser undo");
            MoveHistory(true);
            if (!ReferenceEquals(erasedScene, _currentScene)) throw new Exception("Eraser redo");
            MoveHistory(false);
        }
        finally
        {
            _hiddenObjects.Remove(painted[0].Id);
            _fixedObjects.Remove(painted[1].Id);
            File.Delete(graphPath);
        }
        MoveHistory(false);
        if (!ReferenceEquals(before, _currentScene)) throw new Exception("Undo paint after eraser");
        StampColliderInput.IsChecked = false;
        _gridStep = stampGrid;
        _cameraZoom = zoom;
        _cameraOffset = offset;
        RenderScene();
        await VerifySpriteLibraryImportAsync(asset, target);
    }

    /// <summary>Verifies selected library imports do not edit the scene, overwrite files, or accept invalid images.</summary>
    private async Task VerifySpriteLibraryImportAsync(string asset, string target)
    {
        if (!ImportLibraryButton.IsEnabled) throw new Exception("Library import unavailable");
        var root = Directory.CreateTempSubdirectory("ForgeLibrarySmoke");
        var directory = Path.GetDirectoryName(_currentProject!.ProjectFilePath)!;
        var spriteDirectory = Path.GetDirectoryName(target)!;
        var baseline = _currentScene!;
        var selection = _selectedEntityId;
        var undo = UndoMenu.IsEnabled;
        var redo = RedoMenu.IsEnabled;
        var original = File.ReadAllBytes(target);
        var sourceA = Path.Combine(Directory.CreateDirectory(Path.Combine(root.FullName, "A")).FullName, Path.GetFileName(target));
        var sourceB = Path.Combine(Directory.CreateDirectory(Path.Combine(root.FullName, "B")).FullName, Path.GetFileName(target).ToUpperInvariant());
        var invalid = Path.Combine(root.FullName, "broken.png");
        var wrongFormat = Path.Combine(root.FullName, "wrong.jpg");
        var tooLarge = Path.Combine(root.FullName, "large.png");
        var jpeg = Path.Combine(root.FullName, "valid.jpg");
        var imported = new List<string>();
        try
        {
            File.WriteAllBytes(sourceA, original);
            File.WriteAllBytes(sourceB, original);
            File.WriteAllText(invalid, "not a PNG");
            File.WriteAllBytes(wrongFormat, original);
            using (var stream = File.Create(tooLarge)) stream.SetLength(SpriteLibraryImporter.MaxFileBytes + 1);
            using (var pixels = new SkiaSharp.SKBitmap(2, 2))
            {
                pixels.Erase(SkiaSharp.SKColors.Red);
                using var encoded = pixels.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
                File.WriteAllBytes(jpeg, encoded.ToArray());
            }
            var sources = new[] { sourceA, sourceB, invalid, wrongFormat, tooLarge, jpeg, target, sourceA };
            var results = await Task.Run(() => SpriteLibraryImporter.Import(directory, sources));
            imported.AddRange(results.Where(item => item.AssetPath is not null && !item.Reused)
                .Select(item => Path.Combine(directory, item.AssetPath!)));
            if (results.Count(item => item.AssetPath is not null && !item.Reused) != 3 ||
                results.Count(item => item.Reused) != 1 || results.Count(item => item.Error is not null) != 4 ||
                results[0].AssetPath is null || results[1].AssetPath is null ||
                string.Equals(results[0].AssetPath, results[1].AssetPath, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(results[0].AssetPath, asset, StringComparison.OrdinalIgnoreCase) ||
                !File.ReadAllBytes(target).SequenceEqual(original) ||
                !File.ReadAllBytes(imported[0]).SequenceEqual(original) ||
                !File.ReadAllBytes(imported[1]).SequenceEqual(original) ||
                !File.ReadAllBytes(sourceA).SequenceEqual(original) ||
                Directory.EnumerateFiles(spriteDirectory, ".forge-import-*.tmp").Any())
                throw new Exception("Library import invalid data, collision, reuse or file preservation");
            PresentSpriteImports(results, assign: false, baseline, selection);
            if (!ReferenceEquals(baseline, _currentScene) || _selectedEntityId != selection ||
                UndoMenu.IsEnabled != undo || RedoMenu.IsEnabled != redo ||
                SpriteAssetsList.Items.Count < 4 || _assetPreviewBitmap is null)
                throw new Exception("Library import mutated scene or did not refresh resources");
            // A stale captured scene cannot be used for assignment; an unchanged selection is still undoable.
            PresentSpriteImports([results[0]], assign: true, baseline with { Name = "Stale snapshot" }, selection);
            if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Import assigned to stale scene");
            PresentSpriteImports([results[0]], assign: true, baseline, selection);
            if (ReferenceEquals(baseline, _currentScene) || !_currentScene!.Entities.Any(e =>
                    e.Id == _selectedEntityId && ForgeSceneSprite2D.ReadAssetPath(e) == results[0].AssetPath))
                throw new Exception("Single import failed to assign selected asset");
            MoveHistory(false);
            if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Single import assignment undo");
            await VerifySpritePickerAndGroupAsync(results[0].AssetPath!, baseline);
            await VerifySpritePresentationAuthoringAsync(results[0].AssetPath!, baseline);
            try
            {
                _ = SpriteLibraryImporter.Import(directory, Enumerable.Repeat(sourceA, SpriteLibraryImporter.MaxFiles + 1).ToArray());
                throw new Exception("Library batch count limit");
            }
            catch (InvalidDataException) { }
            if (!OperatingSystem.IsWindows())
            {
                var redirected = Directory.CreateDirectory(Path.Combine(root.FullName, "redirected")).FullName;
                var outside = Directory.CreateDirectory(Path.Combine(root.FullName, "outside")).FullName;
                Directory.CreateSymbolicLink(Path.Combine(redirected, "Assets"), outside);
                try
                {
                    _ = SpriteLibraryImporter.Import(redirected, [sourceA]);
                    throw new Exception("Library import followed redirected destination");
                }
                catch (InvalidDataException) { }
                if (Directory.EnumerateFileSystemEntries(outside).Any()) throw new Exception("Library wrote through redirected path");
            }
        }
        finally
        {
            SceneCanvas.Children.Clear();
            ClearSpriteAssetPreview();
            ClearSpriteCache();
            foreach (var path in imported) File.Delete(path);
            RefreshSpriteAssets(asset);
            RenderScene();
            root.Delete(true);
        }
    }

    /// <summary>Verifies base sprite group edits, protected selection and a camera-aware eyedropper.</summary>
    private async Task VerifySpritePickerAndGroupAsync(string asset, ForgeSceneManifest baseline)
    {
        var first = ForgeSceneTransform2D.Write(CreateSceneEntity("Picker A"), new ForgeTransform2D(640, 320, 15, 1, 1));
        var second = ForgeSceneTransform2D.Write(CreateSceneEntity("Picker B"), new ForgeTransform2D(800, 320, 0, 0.5, 0.5));
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(first).Append(second).ToArray() };
        var blankGroup = _currentScene;
        RefreshHierarchy(selectionIds: [first.Id, second.Id]);
        RefreshSpriteAssets(asset);
        if (!AssignSpriteButton.IsEnabled || SelectedIds().Length != 2) throw new Exception("Group sprite action");
        _fixedObjects.Add(second.Id);
        OnAssignSpriteClick(this, new RoutedEventArgs());
        _fixedObjects.Remove(second.Id);
        if (!ReferenceEquals(blankGroup, _currentScene)) throw new Exception("Group sprite edited protected selection");
        OnAssignSpriteClick(this, new RoutedEventArgs());
        var assignedGroup = _currentScene!;
        var assigned = assignedGroup.Entities.Where(entity => entity.Id == first.Id || entity.Id == second.Id).ToArray();
        if (assigned.Length != 2 || assigned.Any(entity => ForgeSceneSprite2D.ReadAssetPath(entity) != asset) ||
            ForgeSceneTransform2D.Read(assigned[0]) != ForgeSceneTransform2D.Read(first) ||
            ForgeSceneTransform2D.Read(assigned[1]) != ForgeSceneTransform2D.Read(second) ||
            SelectedIds().Length != 2) throw new Exception("Group sprite assignment changed other state");
        OnAssignSpriteClick(this, new RoutedEventArgs());
        if (!ReferenceEquals(assignedGroup, _currentScene)) throw new Exception("Group sprite no-op history");
        MoveHistory(false);
        if (!ReferenceEquals(blankGroup, _currentScene) || SelectedIds().Length != 2)
            throw new Exception("Group sprite atomic undo");
        MoveHistory(true);
        if (!ReferenceEquals(assignedGroup, _currentScene)) throw new Exception("Group sprite redo");

        SpriteAssetSearch.Text = "not-a-matching-sprite";
        await Task.Delay(100);
        if (!PickSpriteButton.IsEnabled || SpriteAssetsList.Items.Count != 0) throw new Exception("Picker disabled by filter");
        OnPickSpriteClick(this, new RoutedEventArgs());
        var point = ScreenCenter(ForgeSceneTransform2D.Read(first));
        _hiddenObjects.Add(first.Id);
        PickSceneSprite(point);
        _hiddenObjects.Remove(first.Id);
        if (!_spritePickerMode || !ReferenceEquals(assignedGroup, _currentScene)) throw new Exception("Picker hit hidden sprite");
        PickSceneSprite(point);
        if (_spritePickerMode || !_brushMode || _placementAsset != asset ||
            !string.IsNullOrEmpty(SpriteAssetSearch.Text) || SpriteAssetsList.SelectedItem is not SpriteAssetEntry selected ||
            selected.AssetPath != asset || !ReferenceEquals(assignedGroup, _currentScene) || SelectedIds().Length != 2)
            throw new Exception("Picker did not reveal asset and arm brush");
        CancelSpritePlacement();
        MoveHistory(false);
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Picker changed scene or history");
    }

    /// <summary>Check shared material assignment, reference persistence and independent edits.</summary>
    private static void VerifyMaterials(ForgeSceneManifest scene)
    {
        var entity = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Material test" };
        var material = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Glass", Tint = "#82CFE8", Opacity = 45 };
        var assigned = SceneMaterials.Assign(entity, material);
        if (SceneMaterials.Read(assigned) != material.Id ||
            SceneSpritePresentation.Read(assigned) is not { TintRgb: 0x82CFE8, OpacityPercent: 45 })
            throw new Exception("Material assignment");
        var copy = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.Serialize(assigned))!;
        if (SceneMaterials.Read(copy) != material.Id) throw new Exception("Material reference serialization");
        var updated = material with { Tint = "#FF8038", Opacity = 80, Blend = 1 };
        var resolved = SceneMaterials.Resolve(scene with { Entities = [copy] }, [updated]).Entities.Single();
        if (SceneSpritePresentation.Read(resolved) is not { TintRgb: 0xFF8038, OpacityPercent: 80, BlendMode: 1 } ||
            SceneMaterials.Read(resolved) != material.Id || SceneMaterials.Read(SceneMaterials.Detach(resolved)).HasValue)
            throw new Exception("Shared material update and detach");
        bool rejected = false;
        try { SceneMaterials.Validate([material, material]); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected) throw new Exception("Duplicate material identity");
    }

    /// <summary>Checks bounded appearance settings, editor rendering, history, persistence and prefab copying.</summary>
    private async Task VerifySpritePresentationAuthoringAsync(string asset, ForgeSceneManifest baseline)
    {
        VerifyMaterials(baseline);
        var pose = new ForgeTransform2D(10, 20, 15, 1, 1);
        var appearance = new SceneSpritePresentation(50, 50, 0, 20);
        if (appearance.Opacity != 0.5 || appearance.AlphaByte != 128 ||
            appearance.Position(pose, new Point(100, -40)) != new Point(60, -20) ||
            SceneSpritePresentation.Default.Position(pose, new Point(100, -40)) != new Point(10, 20) ||
            new SceneSpritePresentation(100, 200, 200).Position(pose, new Point(100, -40)) != new Point(-90, 60))
            throw new Exception("Sprite appearance coordinates / alpha");
        var first = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(CreateSceneEntity("Appearance"), pose), asset);
        var second = ForgeSceneTransform2D.Write(CreateSceneEntity("Other"), pose);
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(first).Append(second).ToArray() };
        var original = _currentScene;
        RefreshHierarchy(first.Id);
        if (!ApplySpritePresentation.IsEnabled || ResetSpritePresentation.IsEnabled ||
            SpriteOpacityInput.Text != "100" || SpriteParallaxXInput.Text != "100" || SpriteParallaxYInput.Text != "100" || SpriteRenderLayerInput.Text != "0")
            throw new Exception("Sprite appearance defaults");
        SpriteOpacityInput.Text = "50";
        SpriteParallaxXInput.Text = "50";
        SpriteParallaxYInput.Text = "0";
        SpriteRenderLayerInput.Text = "20";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        var changed = _currentScene!;
        var authored = changed.Entities.Single(entity => entity.Id == first.Id);
        if (SceneSpritePresentation.Read(authored) != appearance ||
            ForgeSceneTransform2D.Read(authored) != pose || ForgeSceneSprite2D.ReadAssetPath(authored) != asset ||
            !ReferenceEquals(changed.Entities.Last(), second) ||
            _selectedEntityId != first.Id || !ResetSpritePresentation.IsEnabled ||
            SceneCanvas.Children.OfType<Border>().Single(marker => Equals(marker.Tag, first.Id)).Child is not Image { Opacity: 0.5 })
            throw new Exception("Sprite appearance edit mutated unrelated state or did not render alpha");
        var markers = SceneCanvas.Children.OfType<Border>().Where(marker => Equals(marker.Tag, first.Id) || Equals(marker.Tag, second.Id));
        if (!markers.Select(marker => (Guid)marker.Tag!).SequenceEqual([second.Id, first.Id]) ||
            SceneSpritePresentation.DrawOrder([first, second]).Last().Id != second.Id ||
            SceneSpritePresentation.Read(new SceneSpritePresentation(30, 40, 50).Write(first))?.RenderLayer != 0 ||
            authored.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 2)
            throw new Exception("Layer order, stable ties or old schema");
        RefreshHierarchy(second.Id);
        _ = ShowLayerMenu(ScreenCenter(pose));
        if (_selectedEntityId != first.Id) throw new Exception("Context picker ignored foreground layer");
        OnPickSpriteClick(this, new RoutedEventArgs());
        PickSceneSprite(ScreenCenter(pose));
        if (_spritePickerMode || !_brushMode || _placementAsset != asset) throw new Exception("Eyedropper ignored foreground layer");
        CancelSpritePlacement();
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Sprite appearance no-op");
        SpriteOpacityInput.Text = "101";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Invalid opacity accepted");
        SpriteOpacityInput.Text = "50";
        SpriteParallaxXInput.Text = "-1";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Invalid parallax accepted");
        RefreshHierarchy(first.Id);
        SpriteRenderLayerInput.Text = "1001";
        OnSpritePresentationClick(ApplySpritePresentation, new RoutedEventArgs());
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Invalid render layer accepted");
        RefreshHierarchy(first.Id);
        _fixedObjects.Add(first.Id);
        OnSpritePresentationClick(ResetSpritePresentation, new RoutedEventArgs());
        _fixedObjects.Remove(first.Id);
        RefreshHierarchy(selectionIds: [first.Id, second.Id]);
        OnSpritePresentationClick(ResetSpritePresentation, new RoutedEventArgs());
        if (!ReferenceEquals(changed, _currentScene) || ApplySpritePresentation.IsEnabled)
            throw new Exception("Appearance edited group or protected object");
        RefreshHierarchy(first.Id);
        OnSpritePresentationClick(ResetSpritePresentation, new RoutedEventArgs());
        var reset = _currentScene!;
        if (SceneSpritePresentation.Read(reset.Entities.Single(entity => entity.Id == first.Id)).HasValue || ResetSpritePresentation.IsEnabled)
            throw new Exception("Appearance reset did not remove only its component");
        MoveHistory(false);
        if (!ReferenceEquals(changed, _currentScene)) throw new Exception("Appearance reset undo");
        MoveHistory(true);
        if (!ReferenceEquals(reset, _currentScene)) throw new Exception("Appearance reset redo");
        MoveHistory(false);
        MoveHistory(false);
        if (!ReferenceEquals(original, _currentScene)) throw new Exception("Appearance edit undo");
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Appearance fixture history");

        // A lower-Y object is behind another within one layer, even when stored later.
        var upper = ForgeSceneTransform2D.Write(first, pose with { PositionY = 10 });
        var lower = ForgeSceneTransform2D.Write(second, pose with { PositionY = 30 });
        var elevated = (SceneSpritePresentation.Default with { RenderLayer = 1 }).Write(upper);
        var offset = (SceneSpritePresentation.Default with { SortOffsetY = 30 }).Write(upper);
        if (SceneSpritePresentation.DrawOrder([lower, upper]).Last().Id != upper.Id ||
            SceneSpritePresentation.DrawOrder([lower, upper], true).Last().Id != lower.Id ||
            SceneSpritePresentation.DrawOrder([lower, elevated], true).Last().Id != elevated.Id ||
            SceneSpritePresentation.DrawOrder([offset, lower], true).Last().Id != upper.Id ||
            SceneSpritePresentation.DrawOrder([first, second], true).Last().Id != second.Id ||
            SceneSpritePresentation.Read(offset)?.SortOffsetY != 30 ||
            offset.Components.Single(c => c.TypeId == SceneSpritePresentation.TypeId).SchemaVersion != 3)
            throw new Exception("Depth sort order, layer precedence, ties or v3 serialization");
        RememberScene();
        _currentScene = baseline with { Entities = [lower, upper] };
        RefreshHierarchy(upper.Id);
        var manual = _currentScene;
        if (!DepthSortInput.IsEnabled || DepthSortInput.IsChecked == true) throw new Exception("Depth sort default");
        DepthSortInput.IsChecked = true;
        OnDepthSortClick(DepthSortInput, new RoutedEventArgs());
        var depthScene = _currentScene!;
        var depthMarkers = SceneCanvas.Children.OfType<Border>().Where(marker => Equals(marker.Tag, upper.Id) || Equals(marker.Tag, lower.Id));
        if (!SceneDepthSort.Read(depthScene) || !depthMarkers.Select(marker => (Guid)marker.Tag!).SequenceEqual([upper.Id, lower.Id]))
            throw new Exception("Depth sort did not affect editor drawing");
        _ = ShowLayerMenu(ScreenCenter(pose));
        if (_selectedEntityId != lower.Id) throw new Exception("Depth sort context picker ignored foreground");
        MoveHistory(false);
        if (!ReferenceEquals(manual, _currentScene) || DepthSortInput.IsChecked == true) throw new Exception("Depth sort undo");
        MoveHistory(true);
        if (!ReferenceEquals(depthScene, _currentScene) || DepthSortInput.IsChecked != true) throw new Exception("Depth sort redo");
        MoveHistory(false);
        MoveHistory(false);
        if (!ReferenceEquals(baseline, _currentScene)) throw new Exception("Depth sort fixture history");

        // Use an independent temporary project for disk roundtrips; do not save the editor's active scene.
        var root = Directory.CreateTempSubdirectory("forge-appearance-");
        try
        {
            var project = await _projectService.CreateAsync(root.FullName, "Appearance");
            var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
            var path = Path.Combine(directory, asset);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var input = Avalonia.Platform.AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")))
            using (var output = File.Create(path)) input.CopyTo(output);
            var scene = await _projectService.LoadMainSceneAsync(project);
            scene = scene with { Entities = [authored] };
            await _projectService.SaveSceneAsync(project, scene);
            var loaded = await _projectService.LoadMainSceneAsync(project);
            if (SceneSpritePresentation.Read(loaded.Entities.Single()) != appearance)
                throw new Exception("Appearance scene reload");
            var duplicate = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Appearance copy");
            if (SceneSpritePresentation.Read(duplicate.Entities.Single()) != appearance || duplicate.Entities.Single().Id == first.Id)
                throw new Exception("Appearance duplicated scene");
            var prefab = await _projectService.CreatePrefabAsync(project, "Appearance prefab", authored);
            var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
            if (SceneSpritePresentation.Read(instance) != appearance || instance.Id == first.Id || ForgeSceneSprite2D.ReadAssetPath(instance) != asset)
                throw new Exception("Appearance prefab");
            foreach (var invalid in new object[] { "50", 101, JsonSerializer.SerializeToElement(50.1), true })
            {
                var invalidEntity = authored with { Components = authored.Components.Select(component => component.TypeId == SceneSpritePresentation.TypeId
                    ? component with { Data = new(component.Data) { ["opacity_percent"] = invalid } } : component).ToArray() };
                try
                {
                    await _projectService.SaveSceneAsync(project, scene with { Entities = [invalidEntity] });
                    throw new Exception("Appearance invalid stored field accepted");
                }
                catch (InvalidDataException) { }
            }
            foreach (var invalidLayer in new object[] { "-2", 1001, -1001, JsonSerializer.SerializeToElement(1.5), false })
            {
                var invalidEntity = authored with { Components = authored.Components.Select(component => component.TypeId == SceneSpritePresentation.TypeId
                    ? component with { Data = new(component.Data) { ["render_layer"] = invalidLayer } } : component).ToArray() };
                try
                {
                    await _projectService.SaveSceneAsync(project, scene with { Entities = [invalidEntity] });
                    throw new Exception("Invalid stored layer accepted");
                }
                catch (InvalidDataException) { }
            }
            if (SceneSpritePresentation.Read((await _projectService.LoadMainSceneAsync(project)).Entities.Single()) != appearance)
                throw new Exception("Appearance invalid edit corrupted saved data");
            // Save and reload a v3 baseline and scene option; duplicate retains both.
            var depthSaved = SceneDepthSort.Write(scene with { Entities = [offset, lower] }, true);
            await _projectService.SaveSceneAsync(project, depthSaved);
            var depthLoaded = await _projectService.LoadMainSceneAsync(project);
            if (!SceneDepthSort.Read(depthLoaded) || SceneSpritePresentation.Read(depthLoaded.Entities[0])?.SortOffsetY != 30)
                throw new Exception("Depth sort save/load");
            var depthCopy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Depth copy");
            if (!SceneDepthSort.Read(depthCopy) || SceneSpritePresentation.Read(depthCopy.Entities[0])?.SortOffsetY != 30)
                throw new Exception("Depth sort scene copy");
            foreach (var invalid in new object[] { "true", 1, JsonSerializer.SerializeToElement(1) })
            {
                try
                {
                    await _projectService.SaveSceneAsync(project, depthSaved with { Settings = new(depthSaved.Settings) { [SceneDepthSort.Key] = invalid } });
                    throw new Exception("Invalid depth sort setting accepted");
                }
                catch (InvalidDataException) { }
            }
            foreach (var invalid in new object[] { "30", 10001, -10001, true })
            {
                var invalidEntity = offset with { Components = offset.Components.Select(component => component.TypeId == SceneSpritePresentation.TypeId
                    ? component with { Data = new(component.Data) { ["sort_offset_y"] = invalid } } : component).ToArray() };
                try
                {
                    await _projectService.SaveSceneAsync(project, depthSaved with { Entities = [invalidEntity, lower] });
                    throw new Exception("Invalid stored sort offset accepted");
                }
                catch (InvalidDataException) { }
            }
            using (var world = EngineRuntimeService.StartScene(directory, [lower, upper], upper, 180, "WASD", depthSort: true))
            {
                if (!world.DepthSortEnabled || world.DrawOrder(world.CaptureSnapshot()).Last().Id != lower.Id)
                    throw new Exception("Initial runtime depth order");
                var frame = world.CaptureSnapshot();
                var reversed = new RuntimeSnapshotFrame(frame.OrderBy(item => item.Id == lower.Id ? 0 : 1).ToList());
                var sorted = world.DrawOrder(reversed);
                if (sorted.Last().Id != lower.Id || !ReferenceEquals(sorted, world.DrawOrder(reversed)))
                    throw new Exception("Immutable depth order cache");
                var newFrame = new RuntimeSnapshotFrame(frame.ToList());
                if (ReferenceEquals(sorted, world.DrawOrder(newFrame))) throw new Exception("Stale depth order cache");
                world.SetPaused(true);
                world.SetPreviewFocus(true);
                world.SetMovementKey(2, true);
                for (int tick = 0; tick < 30; tick++) world.Step();
                world.SetMovementKey(2, false);
                if (world.DrawOrder(world.CaptureSnapshot()).Last().Id != upper.Id)
                    throw new Exception("Depth order did not follow live movement");
            }
            using (var world = EngineRuntimeService.StartScene(directory, [lower, upper], upper, 180, "WASD"))
                if (world.DepthSortEnabled || world.DrawOrder(world.CaptureSnapshot()).Last().Id != upper.Id)
                    throw new Exception("Legacy runtime order changed");

        }
        finally { root.Delete(true); }
    }

    /// <summary>Authors a timer-driven fade over the real runtime, preserving the visual parallax and original scene.</summary>
    private async Task VerifyOpacityGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф непрозрачности");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var pose = new ForgeTransform2D(10, 20, 0, 1, 1);
        var appearance = new SceneSpritePresentation(80, 50, 0);
        var entity = appearance.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Fade" }, pose));
        scene = scene with { Entities = [entity] };
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Fade", [], sceneEntities: ProjectService.GraphEntities(scene));
        var variable = draft.AddVariable("Alpha", 0);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var initial = draft.AddNode(GraphNodeTypes.SetOpacity, 240, 40);
        draft.SetProperties(initial, "", entity.Id, 0);
        draft.Connect(start, "out", initial); draft.Connect(initial, "out", message);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 240);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 200, 240);
        draft.SetProperties(add, "", variable, 30);
        var fade = draft.AddNode(GraphNodeTypes.SetOpacity, 400, 240);
        draft.SetProperties(fade, "", entity.Id, 0, operandVariable: variable);
        draft.Connect(timer, "out", add); draft.Connect(add, "out", fade); draft.Connect(fade, "out", end);
        var expected = draft.Document;
        try { draft.SetProperties(initial, "", entity.Id, 101); throw new Exception("Invalid opacity accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphOpacityInvalid")) { }
        try { draft.SetProperties(fade, "", entity.Id, 0, operandVariable: Guid.NewGuid()); throw new Exception("Unknown alpha variable accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphVariableInvalid")) { }
        if (!ReferenceEquals(draft.Document, expected)) throw new Exception("Invalid graph alpha mutated draft");
        draft.SetProperties(fade, "", entity.Id, 60);
        draft.Undo(false);
        if (!ReferenceEquals(draft.Document, expected)) throw new Exception("Graph opacity undo");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, expected, null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var sceneBytes = File.ReadAllBytes(scene.SceneFilePath);
        var dialog = new GraphEditorWindow(project, scene, source);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "FindGraphNodeText");
            search.Text = fade.ToString("D");
            await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            ComboBox Operand() => dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "OpacityOperandInput");
            TextBox Percent() => dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "OpacityPercentInput");
            if (Operand().Items.Count != 2 || Operand().SelectedIndex != 1 || Percent().IsEnabled)
                throw new Exception("Graph opacity variable inspector");
            Operand().SelectedIndex = 0;
            if (!Percent().IsEnabled) throw new Exception("Constant input disabled");
            Percent().Text = "55";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (Operand().SelectedIndex != 0 || Percent().Text != "55")
                throw new Exception("Graph opacity constant applied");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (Operand().SelectedIndex != 1 || Percent().IsEnabled)
                throw new Exception("Graph opacity inspector undo");
            dialog.Close(false);
            await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Opacity copy");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        if (copied is null || copy.Entities.Single().Id == entity.Id || copied.Document.Nodes.Where(n => n.NodeTypeId == GraphNodeTypes.SetOpacity)
            .Any(n => SceneGraphDraft.ReadId(n, "entity_id") != copy.Entities.Single().Id))
            throw new Exception("Opacity reference not remapped");
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default, graph: asset.Compiled))
        {
            world.SetPaused(true);
            void Check(int opacity)
            {
                var snapshot = world.CaptureSnapshot().Single();
                if (snapshot.Presentation != (appearance with { OpacityPercent = opacity }) || snapshot.Transform != pose ||
                    !snapshot.Visible || world.InspectLogic()?.Error is not null)
                    throw new Exception($"Opacity graph changed nonvisual state or wrong alpha: {opacity}");
            }
            Check(0);
            foreach (int opacity in new[] { 30, 60, 90, 100, 100 })
            {
                world.Step();
                Check(opacity);
            }
        }
        using (var fresh = new EngineRuntimeService(directory, scene.Entities))
            if (fresh.CaptureSnapshot().Single().Presentation != appearance) throw new Exception("Graph opacity leaked after restart");
        if (!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes) ||
            (await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != source?.Digest)
            throw new Exception("Graph opacity mutated source");
    }

    /// <summary>Live native reads retain immutable identities without allowing old frames to change.</summary>
    private static void VerifyRuntimeSnapshotReuse(string directory)
    {
        const string asset = "Assets/Sprites/test.png";
        string nextAsset = $"Assets/Sprites/кадр-{Guid.NewGuid():N}.png";
        string nextFile = Path.Combine(directory, nextAsset);
        File.Copy(Path.Combine(directory, asset), nextFile);
        try
        {
            var left = new TileSourceRect(0, 0, 1, 1);
            var right = new TileSourceRect(1, 0, 1, 1);
            var animated = new SceneSpriteAnimation([asset, nextAsset, nextAsset], 60, true,
                Regions: [left, left, right]).Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Кадр" });
            var player = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Player" },
                ForgeTransform2D.Default);
            var stationary = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Static" }, asset);
            ForgeSceneEntity[] entities = [animated, player, stationary];
            using (var world = EngineRuntimeService.StartScene(directory, entities, player, 100, "WASD"))
            {
                var first = world.CaptureSnapshot();
                var stable = world.CaptureSnapshot();
                if (!ReferenceEquals(first, stable) || first is IList<RuntimeEntitySnapshot> || first.Count != 3 ||
                    !ReferenceEquals(world.DrawOrder(first), first) ||
                    first[0].SpriteAssetPath != asset || first[0].Region != left || first[1].SpriteAssetPath is not null)
                    throw new Exception("Unchanged ECS frame identity, immutable collection or ordered fast path");
                world.SetPaused(true);
                world.Step();
                var second = world.CaptureSnapshot();
                if (second[0].SpriteAssetPath != nextAsset || second[0].Region != left || ReferenceEquals(first[0], second[0]) ||
                    !ReferenceEquals(first[1], second[1]) || !ReferenceEquals(first[2], second[2]))
                    throw new Exception("Native UTF-8 animation path did not invalidate just its own snapshot");
                world.SetPreviewFocus(true);
                world.SetMovementKey(3, true);
                world.Step();
                var third = world.CaptureSnapshot();
                if (third[0].Region != right || ReferenceEquals(second[0], third[0]) ||
                    !ReferenceEquals(second[0].SpriteAssetPath, third[0].SpriteAssetPath) ||
                    third[1].Transform.PositionX <= first[1].Transform.PositionX || ReferenceEquals(second[1], third[1]) ||
                    !ReferenceEquals(first[2], third[2]) || first[0].SpriteAssetPath != asset || first[0].Region != left ||
                    second[0].SpriteAssetPath != nextAsset || second[0].Region != left || first[1].Transform != ForgeTransform2D.Default)
                    throw new Exception("Changed region/movement or immutable previous snapshot");
                var again = world.CaptureSnapshot();
                if (!ReferenceEquals(third, again) || ReferenceEquals(first, third) || ReferenceEquals(second, third))
                    throw new Exception("Stable changed state was not reused");
            }
            // Same authored UUIDs in a new native world must be read anew, not share a previous world's cache.
            using (var fresh = EngineRuntimeService.StartScene(directory, entities, player, 100, "WASD"))
            {
                var state = fresh.CaptureSnapshot();
                if (state[0].SpriteAssetPath != asset || state[0].Region != left || state[1].Transform != ForgeTransform2D.Default)
                    throw new Exception("Snapshot cache leaked across worlds");
                RuntimeEntitySnapshot[] unsorted = [state[0] with { Presentation = new SceneSpritePresentation(100, 0, 0, 2) }, state[1], state[2]];
                if (!fresh.DrawOrder(unsorted).Select(item => item.Id).SequenceEqual([player.Id, stationary.Id, animated.Id]))
                    throw new Exception("Unsorted frame lost stable layer ordering");
            }
            using (var depth = EngineRuntimeService.StartScene(directory, entities, player, 100, "WASD", depthSort: true))
            {
                var source = depth.CaptureSnapshot();
                RuntimeEntitySnapshot[] unsorted = [source[0] with { Transform = source[0].Transform with { PositionY = 20 } }, source[1], source[2]];
                var sorted = depth.DrawOrder(unsorted).ToArray();
                if (!sorted.Select(item => item.Id).SequenceEqual([player.Id, stationary.Id, animated.Id]) ||
                    !ReferenceEquals(depth.DrawOrder(sorted), sorted)) throw new Exception("Depth sort stable order/fast path");
            }
            // Measure actual allocated managed bytes after warmup; no timing-sensitive CI threshold.
            var crowd = Enumerable.Range(0, 128).Select(index => ForgeSceneSprite2D.Write(
                new ForgeSceneEntity { Id = Guid.NewGuid(), Name = $"Static {index}" }, asset)).ToArray();
            using var batch = EngineRuntimeService.StartScene(directory, crowd, null, 100, "WASD");
            var original = batch.CaptureSnapshot();
            for (int i = 0; i < 20; i++) _ = batch.CaptureSnapshot();
            long before = GC.GetAllocatedBytesForCurrentThread();
            IReadOnlyList<RuntimeEntitySnapshot>? latest = null;
            for (int i = 0; i < 100; i++) latest = batch.CaptureSnapshot();
            long perFrame = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
            if (!ReferenceEquals(original, latest) || !ReferenceEquals(batch.DrawOrder(original), original))
                throw new Exception("Static batch allocated a new frame or sorted an already ordered frame");
            Console.WriteLine($"ECS snapshot cache: 128 static entities, {perFrame} managed bytes per capture; UTF-8/region/pose/old frame/world isolation PASS");
        }
        finally { File.Delete(nextFile); }
    }

    /// <summary>Real software F5 culls only clipped markers; native ECS, parallax and asset identity remain live.</summary>
    private static async Task VerifySoftwareSpriteCullingAsync(string directory)
    {
        const string asset = "Assets/Sprites/test.png";
        string deferred = $"Assets/Sprites/viewport-{Guid.NewGuid():N}.png";
        string deferredFile = Path.Combine(directory, deferred);
        var cameraTarget = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Camera" };
        var near = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Near" }, asset);
        var background = new SceneSpritePresentation(100, 0, 0).Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Parallax" }, new ForgeTransform2D(0, 100, 0, 1, 1)), asset));
        var distant = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Far" },
            new ForgeTransform2D(4000, 0, 45, 1, 1)), deferred);
        var crowd = Enumerable.Range(0, 96).Select(i => ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = $"Crowd {i}" }, new ForgeTransform2D(-4000, i * 75, 0, 1, 1)), asset)).ToArray();
        using var session = EngineRuntimeService.StartScene(directory, [cameraTarget, near, background, distant, ..crowd], null, 100, "WASD");
        var preview = new RuntimePreviewWindow(directory, session, new SceneCamera(cameraTarget.Id, 1));
        try
        {
            preview.Show(); await Task.Delay(150);
            var initial = session.CaptureSnapshot();
            preview.Render(initial);
            var canvas = preview.GetVisualDescendants().OfType<Canvas>().Single(c => c.Children.OfType<Border>().Any(b => Equals(b.Tag, cameraTarget.Id)));
            Border? Marker(Guid id) => canvas.Children.OfType<Border>().SingleOrDefault(b => Equals(b.Tag, id));
            if (initial.Count != 100 || Marker(cameraTarget.Id) is null || Marker(near.Id) is null || Marker(background.Id) is null ||
                Marker(distant.Id) is not null || crowd.Any(e => Marker(e.Id) is not null))
                throw new Exception("Software viewport failed to cull far markers while preserving live entities");
            var backgroundMarker = Marker(background.Id);
            // File is deliberately absent in the first frame; a far object must not poison the bitmap cache.
            File.Copy(Path.Combine(directory, asset), deferredFile);
            var moved = initial.Select(item => item.Id == cameraTarget.Id ? item with
                { Transform = item.Transform with { PositionX = 4000 } } : item).ToArray();
            preview.Render(moved, 1);
            if (preview.CameraCenter.X != 4000 || Marker(distant.Id)?.Child is not Image { Source: not null } ||
                Marker(near.Id) is not null || !ReferenceEquals(backgroundMarker, Marker(background.Id)))
                throw new Exception("Software viewport camera movement, deferred asset or parallax");
            // A wide, rotated marker whose center is outside the viewport still reaches the clipped canvas.
            var edge = moved.Select(item => item.Id == distant.Id ? item with { Transform =
                new ForgeTransform2D(4000 + canvas.Bounds.Width / 2 + 120, 0, 45, 8, 8) } : item).ToArray();
            preview.Render(edge);
            if (Marker(distant.Id) is null || !SpritePreviewGeometry.MayIntersectViewport(new Point(930, 300), 512, 512, new Size(800, 600)) ||
                SpritePreviewGeometry.MayIntersectViewport(new Point(1600, 300), 640, 640, new Size(800, 600)))
                throw new Exception("Rotated edge sprite was incorrectly removed or far bound accepted");
            preview.Render(initial, 1);
            if (Marker(near.Id) is not { Child: Image } || Marker(distant.Id) is not null ||
                !ReferenceEquals(backgroundMarker, Marker(background.Id)) || session.CaptureSnapshot().Count != initial.Count)
                throw new Exception("Software viewport failed to restore marker after return or mutated world");
            Console.WriteLine("Software viewport: 100 live objects, distant markers/asset skipped, rotated edge, parallax and camera return PASS");
        }
        finally { preview.Close(); File.Delete(deferredFile); }
    }

    /// <summary>F5 reads the effective appearance while retaining the real native entity transform and camera center.</summary>
    private static async Task VerifySpritePresentationRuntimeAsync(string directory)
    {
        VerifyRuntimeSnapshotReuse(directory);
        await VerifySoftwareSpriteCullingAsync(directory);
        const string asset = "Assets/Sprites/test.png";
        var pose = new ForgeTransform2D(10, 20, 15, 1, 1);
        var appearance = new SceneSpritePresentation(50, 50, 0, 50);
        var sprite = appearance.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Appearance" }, pose), asset));
        var target = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Camera target" },
            new ForgeTransform2D(100, -40, 0, 1, 1));
        target = SceneBox2D.Write(target, new SceneBox2D(32, 32));
        sprite = SceneParticleEmitter.Write(sprite, new ProjectForge.Gameplay.ParticleEmitterSettings(
            60, 120, 10, 0, 0, 0, 8, 0xFFFFFF));
        var tiles = new SceneTileMap(32, [new TileCell(0, 0, asset), new TileCell(1, 0, asset, Layer: 2)]);
        using var session = EngineRuntimeService.StartScene(directory, [sprite, target], null, 100, "WASD",
            tileMap: tiles, ambientLight: 35);
        session.Update(1.0 / 60);
        var preview = new RuntimePreviewWindow(directory, session, new SceneCamera(target.Id, 1));
        try
        {
            preview.Show();
            await Task.Delay(150);
            var snapshot = session.CaptureSnapshot();
            if (snapshot.Single(item => item.Id == sprite.Id) is not { Presentation: var settings, Transform: var actual } ||
                settings != appearance || actual != pose)
                throw new Exception("Native snapshot appearance changed actual world pose");
            preview.Render(snapshot);
            await Task.Delay(100);
            var marker = preview.GetVisualDescendants().OfType<Border>().Single(item => Equals(item.Tag, sprite.Id));
            var canvas = (Canvas)marker.Parent!;
            if (!canvas.Children.OfType<Border>().Where(item => item.Tag is Guid).Select(item => (Guid)item.Tag!)
                .SequenceEqual([target.Id, sprite.Id]))
                throw new Exception("F5 ignored render layers");
            if (preview.CameraCenter != new Point(100, -40) || marker.Opacity != 0.5 || marker.BorderThickness != new Thickness(0) ||
                marker.Background != Avalonia.Media.Brushes.Transparent || marker.Child is not Image { Margin: var margin } || margin != new Thickness(0) ||
                Math.Abs(Canvas.GetLeft(marker) + marker.Width / 2 - (canvas.Bounds.Width / 2 - 40)) > 1e-6 ||
                Math.Abs(Canvas.GetTop(marker) + marker.Height / 2 - (canvas.Bounds.Height / 2 + 20)) > 1e-6)
                throw new Exception("F5 parallax or opacity not rendered");
            var layers = canvas.Children.OfType<TileMapCanvas>().ToArray();
            var particles = canvas.Children.OfType<ParticleCanvas>().Single();
            var lighting = canvas.Children.OfType<Image>().Single(item => Equals(item.Tag, "forge.light-overlay"));
            if (layers.Length != 2 || layers[0].Foreground || !layers[1].Foreground ||
                canvas.Children.IndexOf(layers[0]) >= canvas.Children.IndexOf(marker) ||
                canvas.Children.IndexOf(marker) >= canvas.Children.IndexOf(particles) ||
                canvas.Children.IndexOf(particles) >= canvas.Children.IndexOf(layers[1]) ||
                canvas.Children.IndexOf(layers[1]) >= canvas.Children.IndexOf(lighting))
                throw new Exception("F5 painter order across layers");
            int changes = 0, detached = 0;
            canvas.Children.CollectionChanged += (_, _) => changes++;
            marker.DetachedFromVisualTree += (_, _) => detached++;
            var originalImage = (Image)marker.Child!;
            var originalSource = originalImage.Source;
            preview.Render(snapshot);
            if (!ReferenceEquals(marker, canvas.Children.OfType<Border>().Single(item => Equals(item.Tag, sprite.Id))) ||
                !ReferenceEquals(originalImage, marker.Child) || !ReferenceEquals(originalImage.Source, originalSource))
                throw new Exception("F5 rebuilt unchanged sprite visuals");
            if (changes != 0 || detached != 0 || !canvas.Children.OfType<TileMapCanvas>().SequenceEqual(layers) ||
                !ReferenceEquals(particles, canvas.Children.OfType<ParticleCanvas>().Single()) ||
                !ReferenceEquals(lighting, canvas.Children.OfType<Image>().Single(item => Equals(item.Tag, "forge.light-overlay"))))
                throw new Exception("F5 unchanged frame altered its visual tree");
            var reordered = snapshot.Select(item => item.Id == sprite.Id ? item with
                { Presentation = appearance with { RenderLayer = -1 } } : item).ToArray();
            preview.Render(reordered);
            if (!canvas.Children.OfType<Border>().Where(item => item.Tag is Guid).Select(item => (Guid)item.Tag!)
                .SequenceEqual([sprite.Id, target.Id]) ||
                !canvas.GetVisualChildren().OfType<Border>().Where(item => item.Tag is Guid).Select(item => (Guid)item.Tag!)
                    .SequenceEqual([sprite.Id, target.Id]) ||
                !ReferenceEquals(marker, canvas.Children.OfType<Border>().Single(item => Equals(item.Tag, sprite.Id))))
                throw new Exception("F5 retained canvas painter order did not change");
            preview.Render(snapshot);
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F8 });
            if (!preview.PhysicsVisible || preview.VisibleParts != 1)
                throw new Exception("F5 retained physics layer missing");
            var debugLayer = canvas.Children.Last();
            int beforeStablePhysics = changes;
            preview.Render(snapshot);
            if (!ReferenceEquals(debugLayer, canvas.Children.Last()) || changes != beforeStablePhysics)
                throw new Exception("F5 stable physics layer rebuilt its visual tree");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F8 });
            if (preview.PhysicsVisible || canvas.Children.Contains(debugLayer))
                throw new Exception("F5 hidden physics layer remained attached");
            session.Update(1.0 / 60);
            preview.Render(session.CaptureSnapshot());
            if (!ReferenceEquals(particles, canvas.Children.OfType<ParticleCanvas>().Single()) || particles.Count != 2)
                throw new Exception("F5 retained particle layer did not update its snapshot");
            var animated = snapshot.Select(item => item.Id == sprite.Id ? item with
            {
                Transform = new ForgeTransform2D(15, 20, 45, 1, 1),
                Presentation = appearance with { OpacityPercent = 75, MirrorFlags = 1 }
            } : item).ToArray();
            preview.Render(animated);
            if (!ReferenceEquals(marker, canvas.Children.OfType<Border>().Single(item => Equals(item.Tag, sprite.Id))) ||
                !ReferenceEquals(originalImage, marker.Child) || marker.Opacity != 0.75 ||
                marker.RenderTransform is not Avalonia.Media.RotateTransform { Angle: 45 } ||
                originalImage.RenderTransform is not Avalonia.Media.ScaleTransform { ScaleX: -1 })
                throw new Exception("F5 retained visual not updated");
            preview.Render(animated.Select(item => item.Id == sprite.Id ? item with { Region = new TileSourceRect(0, 0, 1, 1) } : item).ToArray());
            if (!ReferenceEquals(originalImage, marker.Child) || ReferenceEquals(originalImage.Source, originalSource) || originalImage.Source is null)
                throw new Exception("F5 sprite region did not refresh in reused image");
            preview.Render(snapshot.Select(item => item.Id == sprite.Id ? item with { SpriteAssetPath = "Assets/Sprites/missing.png" } : item).ToArray());
            if (marker.Child is not Viewbox { Child: TextBlock missing } || missing.Text != EditorLocalization.Get("PreviewMissingSprite"))
                throw new Exception("F5 reused image for missing sprite");
            preview.Render(snapshot);
            if (marker.Child is not Image { Source: not null } || marker.BorderThickness != new Thickness(0))
                throw new Exception("F5 did not restore sprite marker after missing asset");
            preview.Render(snapshot.Where(item => item.Id != sprite.Id).ToArray());
            if (canvas.Children.OfType<Border>().Any(item => Equals(item.Tag, sprite.Id)))
                throw new Exception("F5 absent entity retained in visual tree");
            preview.Render(snapshot);
            var recreated = canvas.Children.OfType<Border>().Single(item => Equals(item.Tag, sprite.Id));
            if (ReferenceEquals(marker, recreated) || recreated.Opacity != 0.5 || recreated.Child is not Image { RenderTransform: null })
                throw new Exception("F5 reused stale visual after entity removal");
        }
        finally { preview.Close(); }
    }

    /// <summary>Verifies invalid grids leave assets untouched and valid grids append row-major pixel-exact frames.</summary>
    private void VerifySheetImport(ForgeProjectManifest project, Guid playerId, SceneSpriteAnimation original)
    {
        var root = Path.GetDirectoryName(project.ProjectFilePath)!;
        var sourceAsset = original.Frames[0];
        var sourcePath = Path.Combine(root, sourceAsset);
        var originalBytes = File.ReadAllBytes(sourcePath);
        var folder = Path.GetDirectoryName(sourcePath)!;
        var count = Directory.GetFiles(folder).Length;
        RefreshHierarchy(playerId);
        RefreshSpriteAssets(sourceAsset);
        if (!ImportSheetFrames.IsEnabled) throw new Exception("Sheet import unavailable");
        SheetColumns.Text = "3";
        SheetRows.Text = "2";
        OnSpriteSheetClick(this, new RoutedEventArgs());
        if (HasChanges || Directory.GetFiles(folder).Length != count)
            throw new Exception("Invalid sheet grid changed scene or files");
        if (SpriteSheetImporter.IsValidGrid(new PixelSize(64, 64), 2, 2, 3) ||
            SpriteSheetImporter.IsValidGrid(new PixelSize(8192, 8192), 2, 2, 4))
            throw new Exception("Sheet count or size limit");

        SheetColumns.Text = "2";
        SheetRows.Text = "2";
        OnSpriteSheetClick(this, new RoutedEventArgs());
        var changed = SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))
            ?? throw new Exception("Missing sheet clip");
        if (changed.Frames.Length != original.Frames.Length + 4 ||
            !changed.Frames.Take(2).SequenceEqual(original.Frames) ||
            changed.FramesPerSecond != original.FramesPerSecond || changed.Loop != original.Loop || changed.MotionOnly != original.MotionOnly ||
            Directory.GetFiles(folder).Length != count + 4 || !File.ReadAllBytes(sourcePath).SequenceEqual(originalBytes))
            throw new Exception("Sheet import append or source preservation");

        using var source = new Avalonia.Media.Imaging.Bitmap(sourcePath);
        for (int i = 0; i < 4; i++)
        {
            using var frame = new Avalonia.Media.Imaging.Bitmap(Path.Combine(root, changed.Frames[2 + i]));
            if (frame.PixelSize != new PixelSize(32, 32) ||
                !ReadSheetPixels(source, new PixelRect(i % 2 * 32, i / 2 * 32, 32, 32))
                    .SequenceEqual(ReadSheetPixels(frame, new PixelRect(0, 0, 32, 32))))
                throw new Exception("Sheet frame row-major pixels or alpha mismatch");
        }
        MoveHistory(false);
        if (SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))?.Frames.Length != 2 ||
            Directory.GetFiles(folder).Length != count + 4)
            throw new Exception("Sheet undo must keep assets");
        MoveHistory(true);
        if (SceneSpriteAnimation.Read(_currentScene!.Entities.Single(e => e.Id == playerId))?.Frames.Length != 6)
            throw new Exception("Sheet redo");
    }

    /// <summary>Reads the packed 32-bit bitmap rectangle without resampling.</summary>
    private static unsafe byte[] ReadSheetPixels(Avalonia.Media.Imaging.Bitmap bitmap, PixelRect rect)
    {
        var data = new byte[rect.Width * rect.Height * 4];
        fixed (byte* pointer = data)
            bitmap.CopyPixels(rect, (IntPtr)pointer, data.Length, rect.Width * 4);
        return data;
    }

    /// <summary>Exercises real window callbacks in an isolated test build and temporary project.</summary>
    private async void RunSceneSmoke(object? sender, EventArgs args)
    {
        var root = Directory.CreateTempSubdirectory("ForgeSmoke");
        var result = 1;
        try
        {
            await Task.Delay(150);
            EditorLocalization.Apply("ru");
            if(Environment.GetEnvironmentVariable("FORGE_TEST_EDIT_EXPORT_ONLY")=="1")
            {
                string? package=Environment.GetEnvironmentVariable("FORGE_TEST_PACKAGED_ROOT");
                string? export=Environment.GetEnvironmentVariable("FORGE_TEST_EDIT_EXPORT_PARENT");
                await VerifyEditedAdventureExportAsync(root,package,export);
                result=0;
                return;
            }
            CaptureEditorView("home");
            await VerifyInspectorTransformToolsAsync(root);
            await VerifyGroupTransformAsync(root);
            await VerifyGroupPivotAsync(root);
            await VerifyGroupAppearanceAsync(root);
            await VerifyGroupRuntimeStateAsync(root);
            await VerifyGroupPhysicsAsync(root);
            await VerifyPinnedInspectorAsync(root);
            await VerifySelectionNavigationAsync(root);
            await VerifyHierarchyOrganizerAsync(root);
            await VerifyHierarchyTransformAsync(root);
            await VerifyHierarchyBranchSelectionAsync(root);
            await VerifyBranchPrefabAsync(root);
            await VerifyBranchPrefabRevisionsAsync(root);
            await VerifyHierarchyCollapseAsync(root);
            await VerifyHierarchyRelativeSelectionAsync(root);
            await VerifyHierarchyPathSearchAsync(root);
            await VerifyPrefabBackupRestoreAsync(root);
            await VerifyPrefabOverrideResetAsync(root);
            await VerifyPrefabBatchRefreshAsync(root);
            await VerifyPrefabSourceReplacementAsync(root);
            await VerifyLinkedPrefabAsync(root);
            await VerifyLinkedPrefabRuntimeAsync();
            await VerifyFloatingResourceBrowserAsync(root);
            var project = await _projectService.CreateAsync(root.FullName, "Тест предпросмотра");
            await ShowProjectAsync(project);
            var initial = _currentScene!.Entities.Length;
            OnAddObjectClick(this, new RoutedEventArgs());
            var original = _selectedEntityId;
            if (!HasChanges || original is null || !UndoMenu.IsEnabled) throw new Exception("Add");
            var objectA = _currentScene.Entities.Last();
            var start = ForgeSceneTransform2D.Read(objectA);
            _cameraZoom = 2;
            var center = ScreenCenter(start);
            BeginTransform(objectA, center, DragTool.Move);
            PreviewTransform(center + new Vector(20, 10), false);
            PreviewTransform(center + new Vector(40, 20), false);
            FinishTransform(false);
            if (ForgeSceneTransform2D.Read(_currentScene.Entities.Last()).PositionX != start.PositionX + 20)
                throw new Exception("Zoomed movement");
            MoveHistory(false);
            if (ForgeSceneTransform2D.Read(_currentScene.Entities.Last()) != start) throw new Exception("Drag grouping");
            var (turn, scale) = Handles(objectA);
            if (PickTool(objectA, turn) != DragTool.Rotate || PickTool(objectA, scale) != DragTool.Scale)
                throw new Exception("Handle selection");
            BeginTransform(objectA, turn, DragTool.Rotate);
            PreviewTransform(center + new Vector(40, 0), true);
            if (ForgeSceneTransform2D.Read(_currentScene.Entities.Last()).RotationDegrees != 90)
                throw new Exception("Rotation");
            FinishTransform(true);
            if (!RedoMenu.IsEnabled) throw new Exception("Cancelled gesture cleared redo");
            BeginTransform(objectA, scale, DragTool.Scale);
            PreviewTransform(new Point(2 * scale.X - center.X, 2 * scale.Y - center.Y), true);
            if (ForgeSceneTransform2D.Read(_currentScene.Entities.Last()).ScaleX != 2)
                throw new Exception("Scale");
            FinishTransform(true);
            DuplicateSelection();
            await Task.Delay(180);
            _cameraZoom = 1;
            RenderScene();
            if (SceneTitleText.Text == "SceneTitleWithCount" || SceneObjectCountText.Text == "ObjectCount")
                throw new Exception("Untranslated scene labels");
            await Task.Delay(150);
            CaptureEditorView("editor");
            if (!LeftGrip.IsVisible || !RightGrip.IsVisible || !OutputGrip.IsVisible)
                throw new Exception("Missing workspace splitters");
            var columns = EditorLayoutGrid.ColumnDefinitions;
            var rows = EditorLayoutGrid.RowDefinitions;
            var oldWidth = SceneCanvas.Bounds.Width;
            var oldHeight = SceneCanvas.Bounds.Height;
            columns[0].Width = new GridLength(280);
            columns[4].Width = new GridLength(300);
            rows[2].Height = new GridLength(220);
            await Task.Delay(150);
            if (SceneCanvas.Bounds.Width >= oldWidth || SceneCanvas.Bounds.Height >= oldHeight)
                throw new Exception("Viewport did not resize");
            CaptureEditorView("resized");
            var savedPanels = CapturePanels();
            OnFocusSceneClick(this, new RoutedEventArgs());
            if (LeftGrip.IsVisible || RightGrip.IsVisible || OutputGrip.IsVisible || columns[0].Width.Value != 0)
                throw new Exception("Scene focus did not hide panes");
            OnFocusSceneClick(this, new RoutedEventArgs());
            if (CapturePanels() != savedPanels || !InspectorScrollViewer.IsVisible || !OutputPanelBorder.IsVisible)
                throw new Exception("Scene focus did not restore panes");
            await VerifyWorkspaceDockingAsync();
            var panelSceneBefore = _currentScene;
            var alternatePanels = savedPanels with { Hierarchy = false, Output = false, Step = 32, Snap = true, Visible = false, SwapSides = true, OutputAcrossWidth = true };
            // The real profile dialog captures the current layout, then recalls it from another layout.
            ApplyPanelProfile(alternatePanels);
            OnFocusSceneClick(this, new RoutedEventArgs());
            var profileDialog = BuildWorkspaceProfilesDialog();
            profileDialog.Show();
            await Task.Delay(60);
            var profileName = profileDialog.GetLogicalDescendants().OfType<TextBox>()
                .Single(control => control.Name == "WorkspaceProfileName");
            Button ProfileButton(string name) => profileDialog.GetLogicalDescendants().OfType<Button>()
                .Single(control => control.Name == name);
            profileName.Text = "Smoke";
            await Task.Delay(30);
            ProfileButton("WorkspaceProfileCreate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (_workspaceProfiles.Items.Single().Layout != alternatePanels)
                throw new Exception("Workspace profile creation did not preserve F11 layout");
            ApplyPanelProfile(savedPanels);
            ProfileButton("WorkspaceProfileApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (RightGrip.IsVisible || OutputGrip.IsVisible || !LeftGrip.IsVisible || _focusScene ||
                _gridStep != 32 || !_snapAlways || _showGrid || CapturePanels() != alternatePanels ||
                !ReferenceEquals(panelSceneBefore, _currentScene)) throw new Exception("Workspace profile apply");
            ApplyPanelProfile(savedPanels);
            OnFocusSceneClick(this, new RoutedEventArgs());
            var paletteEntries = PaletteCommands().ToArray();
            if (FilterPalette(paletteEntries, "  ГРАФ   logic ").Length != 1 ||
                FilterPalette(paletteEntries, "hud Интерфейс").Length != 1 ||
                FilterPalette(paletteEntries, "no-such-tool-125").Length != 0 ||
                FilterPalette(paletteEntries, " ").Length != paletteEntries.Length)
                throw new Exception("Workspace command filter");
            FilterPalette(paletteEntries, "profile smoke").Single().Execute();
            if (_focusScene || CapturePanels() != alternatePanels || !ReferenceEquals(panelSceneBefore, _currentScene))
                throw new Exception("Command palette profile application");
            ApplyPanelProfile(savedPanels);
            OnFocusSceneClick(this, new RoutedEventArgs());
            var quickProfile = QuickWorkspaceProfilesMenu.Items.OfType<MenuItem>()
                .Single(item => item.Tag is WorkspaceLayoutProfile);
            quickProfile.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (CapturePanels() != alternatePanels || _focusScene ||
                !ReferenceEquals(panelSceneBefore, _currentScene))
                throw new Exception("Quick workspace menu apply");
            ApplyPanelProfile(savedPanels);
            if (!_workspaceProfiles.TryRemove("Smoke") || CapturePanels() != savedPanels)
                throw new Exception("Workspace profile restore");
            RefreshWorkspaceProfileMenu();
            if (QuickWorkspaceProfilesMenu.Items.OfType<MenuItem>().Any(item => item.Tag is WorkspaceLayoutProfile) ||
                !QuickWorkspaceProfilesMenu.Items.OfType<MenuItem>().Any(item => !item.IsEnabled))
                throw new Exception("Quick workspace menu empty state");
            quickProfile.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            if (CapturePanels() != savedPanels)
                throw new Exception("Removed workspace profile must not apply");
            // The real keyboard settings window stages changes; conflict and cancel never alter dispatch.
            var shortcutDialog = BuildWorkspaceShortcutsDialog();
            shortcutDialog.Show();
            await Task.Delay(60);
            ComboBox ShortcutBox(Window window, string name) => window.GetLogicalDescendants().OfType<ComboBox>()
                .Single(control => control.Name == name);
            Button ShortcutButton(Window window, string name) => window.GetLogicalDescendants().OfType<Button>()
                .Single(control => control.Name == name);
            void SelectShortcut(Window window, string box, string chord)
            {
                var control = ShortcutBox(window, box);
                control.SelectedItem = control.Items.OfType<ShortcutChoice>().Single(c => c.Chord == chord);
            }
            SelectShortcut(shortcutDialog, "ShortcutFocusScene", "Ctrl+Shift+P");
            if (ShortcutButton(shortcutDialog, "ShortcutApply").IsEnabled)
                throw new Exception("Shortcut dialog allowed conflicting bindings");
            SelectShortcut(shortcutDialog, "ShortcutFocusScene", "F2");
            if (!ShortcutButton(shortcutDialog, "ShortcutApply").IsEnabled ||
                _workspaceShortcuts.Bindings.FocusScene != "F11")
                throw new Exception("Shortcut dialog must stage changes");
            ShortcutButton(shortcutDialog, "ShortcutCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (_workspaceShortcuts.Bindings.FocusScene != "F11") throw new Exception("Shortcut cancel");
            shortcutDialog = BuildWorkspaceShortcutsDialog();
            shortcutDialog.Show();
            await Task.Delay(60);
            SelectShortcut(shortcutDialog, "ShortcutFocusScene", "F2");
            ShortcutButton(shortcutDialog, "ShortcutApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (_workspaceShortcuts.Bindings.FocusScene != "F2" ||
                !(ToolTip.GetTip(FocusSceneButton) as string ?? "").Contains("F2"))
                throw new Exception("Shortcut apply and tooltip");
            RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F11 });
            if (_focusScene) throw new Exception("Old shortcut remained active");
            InspectorSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F2 });
            if (_focusScene) throw new Exception("Shortcut intercepted text input");
            RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F2 });
            if (!_focusScene) throw new Exception("New key did not focus scene");
            RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F2 });
            if (_focusScene || !ReferenceEquals(panelSceneBefore, _currentScene))
                throw new Exception("New key did not restore scene");
            shortcutDialog = BuildWorkspaceShortcutsDialog();
            shortcutDialog.Show();
            await Task.Delay(60);
            ShortcutButton(shortcutDialog, "ShortcutReset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ShortcutButton(shortcutDialog, "ShortcutApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (_workspaceShortcuts.Bindings != new WorkspaceShortcutBindings())
                throw new Exception("Shortcut reset");
            OnResetPanels(this, new RoutedEventArgs());
            await Task.Delay(150);
            if (columns[0].Width.Value != 235 || columns[4].Width.Value != 270 || rows[2].Height.Value != 175)
                throw new Exception("Layout reset");
            if (_currentScene.Entities.Length != initial + 2 || _selectedEntityId == original ||
                !_currentScene.Entities.Last().Name.EndsWith(" (копия)", StringComparison.Ordinal))
                throw new Exception("Duplicate");
            var copyId = _selectedEntityId;
            await VerifyGroupSelectionAsync(original!.Value, copyId!.Value);
            var beforeSearch = _currentScene;
            SceneHierarchySearch.Text = "КОПИЯ";
            await Task.Delay(100);
            if (SceneHierarchyList.Items.Count != 1 || _selectedEntityId != copyId ||
                !ReferenceEquals(beforeSearch, _currentScene))
                throw new Exception("Hierarchy search match");
            SceneHierarchySearch.Text = "absent-test-name";
            await Task.Delay(100);
            if (SceneHierarchyList.Items.Count != 0 || _selectedEntityId is not null || SelectedObjectNameInput.IsEnabled)
                throw new Exception("Hierarchy search selection");
            RefreshHierarchy(copyId);
            await Task.Delay(100);
            if (!string.IsNullOrEmpty(SceneHierarchySearch.Text) || _selectedEntityId != copyId ||
                SceneHierarchyList.Items.Count != beforeSearch.Entities.Length || !ReferenceEquals(beforeSearch, _currentScene))
                throw new Exception("Hierarchy search selection reveal");
            for (int attempt = 0; attempt < 2; attempt++)
            {
                AddParameter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(60);
                if (InspectorScrollViewer.ContextMenu is not { IsOpen: true } parameters || parameters.Items.Count == 0)
                    throw new Exception("Inspector parameter menu failed to open");
                parameters.Close();
                await Task.Delay(60);
            }
            // Exercise the real parameter menu, including selection isolation and reset, without editing scene data.
            var lightCard = InspectorScrollViewer.GetLogicalDescendants().OfType<Border>()
                .Single(border => border.Child is Expander { Tag: "LightHeading" });
            if (lightCard.IsVisible) throw new Exception("Unused light card visible by default");
            AddParameter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            var lightMenu = InspectorScrollViewer.ContextMenu ?? throw new Exception("Inspector menu missing");
            var revealLight = lightMenu.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Header, EditorLocalization.Get("LightHeading")));
            revealLight.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            lightMenu.Close();
            await Task.Delay(60);
            if (!lightCard.IsVisible) throw new Exception("Inspector reveal failed");
            RefreshHierarchy(original);
            await Task.Delay(60);
            if (lightCard.IsVisible) throw new Exception("Inspector reveal leaked to another object");
            RefreshHierarchy(copyId);
            await Task.Delay(60);
            if (!lightCard.IsVisible) throw new Exception("Inspector reveal was lost on selection change");
            AddParameter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            var resetMenu = InspectorScrollViewer.ContextMenu ?? throw new Exception("Inspector reset menu missing");
            resetMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, EditorLocalization.Get("InspectorResetReveals")))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            resetMenu.Close();
            await Task.Delay(60);
            if (lightCard.IsVisible) throw new Exception("Inspector reset failed");
            await VerifyInspectorFavoritesAsync();
            var transformCard = InspectorScrollViewer.GetLogicalDescendants().OfType<Border>()
                .Single(border => border.Child is Expander { Tag: "HeadingTransform" });
            var objectCard = InspectorScrollViewer.GetLogicalDescendants().OfType<Border>()
                .Single(border => border.Child is Expander { Tag: "HeadingObject" });
            var transformSection = (Expander)transformCard.Child!;
            transformSection.IsExpanded = false;
            InspectorSearch.Text = EditorLocalization.Get("HeadingTransform").ToLowerInvariant();
            await Task.Delay(60);
            if (!transformCard.IsVisible || !transformSection.IsExpanded || objectCard.IsVisible)
                throw new Exception("Inspector search did not filter and expand the matching section");
            InspectorSearch.Text = EditorLocalization.Get("LightHeading");
            await Task.Delay(60);
            if (lightCard.IsVisible || !InspectorSearchStatus.IsVisible ||
                !InspectorScrollViewer.ContextMenu!.Items.OfType<MenuItem>()
                    .Any(item => Equals(item.Header, EditorLocalization.Get("LightHeading"))))
                throw new Exception("Inspector search did not offer optional matching section");
            InspectorSearch.Text = "zz-no-such-property-012345";
            await Task.Delay(60);
            if (!InspectorSearchStatus.IsVisible || AddParameter.IsEnabled)
                throw new Exception("Inspector zero-result state");
            ClearInspectorSearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if (!string.IsNullOrEmpty(InspectorSearch.Text) || InspectorSearchStatus.IsVisible || transformSection.IsExpanded ||
                !transformCard.IsVisible || !objectCard.IsVisible || lightCard.IsVisible)
                throw new Exception("Inspector clear did not restore original visibility and expansion");
            transformSection.IsExpanded = true;
            if (!ReferenceEquals(beforeSearch, _currentScene)) throw new Exception("Parameter menu modified scene");
            MoveHistory(false);
            if (_selectedEntityId != original || !RedoMenu.IsEnabled) throw new Exception("Undo");
            MoveHistory(true);
            if (!await SaveCurrentAsync() || HasChanges) throw new Exception("Save");
            OnDeleteObjectClick(this, new RoutedEventArgs());
            MoveHistory(false);
            if (HasChanges) throw new Exception("Saved snapshot");
            MoveHistory(true);
            var pending = CanLeaveAsync();
            await Task.Delay(150);
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                throw new Exception("Desktop lifetime missing");
            var prompt = desktop.Windows.Single(window => window != this);
            if (prompt.Title != "Несохранённые изменения") throw new Exception("Localization");
            prompt.Close();
            if (await pending || !HasChanges) throw new Exception("Cancel");
            await ShowProjectAsync(project);
            if (_currentScene.Entities.Length != initial + 2 || HasChanges || UndoMenu.IsEnabled)
                throw new Exception("Reload");
            // Restrict only this disposable project's directory, never its files or the user's folders.
            if (OperatingSystem.IsWindows())
            {
                var folder = new DirectoryInfo(Path.GetDirectoryName(project.ProjectFilePath)!);
                using var identity = WindowsIdentity.GetCurrent();
                var acl = folder.GetAccessControl();
                acl.AddAccessRule(new FileSystemAccessRule(identity.User!,
                    FileSystemRights.DeleteSubdirectoriesAndFiles, AccessControlType.Deny));
                folder.SetAccessControl(acl);
            }
            var moved = _currentScene.Entities.Last();
            RefreshHierarchy(moved.Id);
            if (RaiseLayer.IsEnabled || !LowerLayer.IsEnabled) throw new Exception("Front boundary");
            OnLayerClick(LowerLayer, new RoutedEventArgs());
            if (_currentScene.Entities[^2].Id != moved.Id) throw new Exception("Lower layer");
            MoveHistory(false);
            if (HasChanges || _selectedEntityId != moved.Id) throw new Exception("Undo layer");
            OnLayerClick(ToBack, new RoutedEventArgs());
            if (_currentScene.Entities[0].Id != moved.Id || LowerLayer.IsEnabled) throw new Exception("Back boundary");
            ObjectEnabledInput.IsChecked = false;
            OnObjectEnabledClick(this, new RoutedEventArgs());
            if (!await SaveCurrentAsync()) throw new Exception("Layer save");
            await ShowProjectAsync(project);
            if (_currentScene.Entities[0].Id != moved.Id || _currentScene.Entities[0].Enabled)
                throw new Exception("Layer reload");
            var activeIds = _currentScene.Entities.Where(item => item.Enabled).Select(item => item.Id).ToArray();
            const string asset = "Assets/Sprites/test.png";
            var target = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, asset);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (var input = Avalonia.Platform.AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")))
            using (var output = File.Create(target))
                input.CopyTo(output);
            var spriteEntity = _currentScene.Entities[^1].Id;
            RefreshHierarchy(spriteEntity);
            RefreshSpriteAssets(asset);
            if (!AssignSpriteButton.IsEnabled || SpriteAssetsList.Items.Count != 1)
                throw new Exception("Sprite resource listing");
            await VerifyResourceBrowserAsync(project, asset);
            await VerifySpriteBrowserAsync(asset, target);
            await VerifySpritePresentationRuntimeAsync(Path.GetDirectoryName(project.ProjectFilePath)!);
            OnAssignSpriteClick(this, new RoutedEventArgs());
            if (ForgeSceneSprite2D.ReadAssetPath(_currentScene.Entities[^1]) != asset || !RemoveSpriteButton.IsEnabled)
                throw new Exception("Existing sprite assignment");
            OnRemoveSpriteClick(this, new RoutedEventArgs());
            if (!File.Exists(target) || ForgeSceneSprite2D.ReadAssetPath(_currentScene.Entities[^1]) is not null ||
                RemoveSpriteButton.IsEnabled)
                throw new Exception("Remove sprite reference");
            MoveHistory(false);
            if (ForgeSceneSprite2D.ReadAssetPath(_currentScene.Entities[^1]) != asset)
                throw new Exception("Undo sprite removal");
            MoveHistory(false);
            if (ForgeSceneSprite2D.ReadAssetPath(_currentScene.Entities[^1]) is not null)
                throw new Exception("Undo sprite assignment");
            MoveHistory(true);
            if (ForgeSceneSprite2D.ReadAssetPath(_currentScene.Entities[^1]) != asset)
                throw new Exception("Redo sprite assignment");
            var prefabSource = _currentScene.Entities[^1];
            var beforeTemplate = _currentScene;
            PrefabNameInput.Text = "Декорация";
            if (!await SavePrefabAsync() || !InsertPrefabButton.IsEnabled || _currentScene != beforeTemplate)
                throw new Exception("Save standalone prefab");
            const string prefabFile = "Декорация.forgePrefab";
            var prefabPath = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs", prefabFile);
            var prefabText = await File.ReadAllTextAsync(prefabPath);
            try
            {
                await _projectService.CreatePrefabAsync(project, "Декорация", prefabSource);
                throw new Exception("Duplicate prefab accepted");
            }
            catch (IOException) { }
            if (await File.ReadAllTextAsync(prefabPath) != prefabText)
                throw new Exception("Existing prefab overwritten");
            try
            {
                await _projectService.InstantiatePrefabAsync(project, "../" + prefabFile);
                throw new Exception("Prefab path traversal accepted");
            }
            catch (ArgumentException) { }
            var stampA = await _projectService.InstantiatePrefabAsync(project, prefabFile);
            var stampB = await _projectService.InstantiatePrefabAsync(project, prefabFile);
            if (stampA.Id == stampB.Id || stampA.Id == prefabSource.Id ||
                ForgeSceneTransform2D.Read(stampA) != ForgeSceneTransform2D.Read(prefabSource) ||
                ForgeSceneSprite2D.ReadAssetPath(stampA) != asset || stampA.Enabled != prefabSource.Enabled)
                throw new Exception("Prefab copy data and identity");
            OnRunClick(this, new RoutedEventArgs());
            var preview = _runtimePreview ?? throw new Exception("Runtime preview failed to open");
            await Task.Delay(450);
            if (_runtimeService is null || !_runtimeService.CaptureSnapshot().Select(item => item.Id).SequenceEqual(activeIds))
                throw new Exception("Preview visibility or order");
            if (_runtimeFrameCount == 0) throw new Exception("Runtime failed to advance");
            if (Environment.GetEnvironmentVariable("FORGE_TEST_NATIVE_PREVIEW") == "1")
            {
                preview.ToggleNativePreview();
                await Task.Delay(1200);
                if (!preview.IsNativeRendererVisible || _runtimeService?.RendererActive != true ||
                    _runtimeFrameCount == 0) throw new Exception("Native preview did not start");
                if (!preview.UploadedImage || preview.SubmittedSprites != activeIds.Length)
                    throw new Exception("Native sprite submission failed");
                var frames = _runtimeFrameCount;
                preview.Width += 80;
                preview.Height += 45;
                await Task.Delay(600);
                if (!preview.IsNativeRendererVisible || _runtimeFrameCount <= frames)
                    throw new Exception("Native preview stalled on resize");
                preview.ToggleNativePreview();
                await Task.Delay(250);
                if (preview.IsNativeRendererVisible || _runtimeService is null)
                    throw new Exception("Failed to restore 2D preview");
            }
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F7 });
            if (!_runtimePaused || !StepRuntimeButton.IsEnabled) throw new Exception("Preview pause");
            var runtime = _runtimeService ?? throw new Exception("Missing preview service");
            runtime.SetPreviewFocus(true);
            var baseline = runtime.CaptureSnapshot().Single(item => item.Id == spriteEntity).Transform;
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.D });
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Right });
            var before = _runtimeFixedStepCount;
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F6 });
            if (_runtimeFixedStepCount != before + 1 || !_runtimePaused) throw new Exception("Paused step");
            var movedOnce = runtime.CaptureSnapshot().Single(item => item.Id == spriteEntity).Transform;
            if (movedOnce.PositionX != baseline.PositionX + 3) throw new Exception("WASD movement");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = Key.D });
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Up });
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F6 });
            var diagonal = runtime.CaptureSnapshot().Single(item => item.Id == spriteEntity).Transform;
            if (Math.Abs(diagonal.PositionX - movedOnce.PositionX - 3 / Math.Sqrt(2)) > 0.00001 ||
                diagonal.PositionY >= movedOnce.PositionY) throw new Exception("Arrow and diagonal movement");
            runtime.SetPreviewFocus(false);
            runtime.SetPreviewFocus(true);
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F6 });
            if (runtime.CaptureSnapshot().Single(item => item.Id == spriteEntity).Transform != diagonal)
                throw new Exception("Movement continued after focus loss");
            if (ForgeSceneTransform2D.Read(_currentScene.Entities.Single(item => item.Id == spriteEntity)) != baseline)
                throw new Exception("Preview modified editor transform");
            preview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.F7 });
            if (_runtimePaused) throw new Exception("Preview resume");
            preview.Close();
            if (_runtimeTimer is not null || _runtimeService is not null || !RunPreviewButton.IsEnabled)
                throw new Exception("Preview close leaked the session");
            OnRunClick(this, new RoutedEventArgs());
            await Task.Delay(350);
            if (_runtimePreview is null || _runtimeFrameCount == 0) throw new Exception("F5 restart");
            StopRuntime();
            if (!await SaveCurrentAsync()) throw new Exception("Save before scene switch");
            var mainId = _currentScene.SceneId;
            SelectVisibleObjects();
            CopySelection(false);
            var mainEntities = _currentScene.Entities.Select(item => item.Id).ToArray();
            var mainRuntimeEntities = _currentScene.Entities.Where(item => item.Enabled).Select(item => item.Id).ToArray();
            if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, "Вторая сцена")) ||
                _currentScene.SceneId == mainId || _currentScene.Entities.Length != 0 || UndoMenu.IsEnabled)
                throw new Exception("Create separate scene");
            PasteSelection(true);
            if (mainEntities.Length == 0 || _currentScene.Entities.Length != mainEntities.Length ||
                _currentScene.Entities.Any(e => mainEntities.Contains(e.Id))) throw new Exception("Paste across scenes");
            MoveHistory(false);
            if (_currentScene!.Entities.Length != 0 || HasChanges) throw new Exception("Undo across scenes");
            ClearObjectClipboard();
            if (PasteOriginalMenu.IsEnabled || PasteObjectsMenu.IsEnabled) throw new Exception("Clear clipboard");
            RefreshPrefabs(prefabFile);
            if (!await InsertPrefabAsync() || _currentScene.Entities.Single().Id == prefabSource.Id ||
                ForgeSceneSprite2D.ReadAssetPath(_currentScene.Entities.Single()) != asset)
                throw new Exception("Insert template into separate scene");
            MoveHistory(false);
            if (_currentScene.Entities.Length != 0 || !File.Exists(prefabPath))
                throw new Exception("Undo prefab insertion");
            MoveHistory(true);
            if (_currentScene.Entities.Length != 1)
                throw new Exception("Redo prefab insertion");
            MoveHistory(false);
            OnAddObjectClick(this, new RoutedEventArgs());
            var secondId = _currentScene.SceneId;
            var secondEntityId = _selectedEntityId;
            PlayerSpeed.Text = "240,5";
            OnPlayerClick(AssignPlayer, new RoutedEventArgs());
            var expectedPlayer = new ScenePlayer(secondEntityId, 240.5);
            if (ScenePlayer.Read(_currentScene) != expectedPlayer) throw new Exception("Assign player");
            CameraZoomInput.Text = "1,5";
            OnCameraClick(AssignCamera, new RoutedEventArgs());
            var expectedCamera = new SceneCamera(secondEntityId, 1.5);
            if (SceneCamera.Read(_currentScene) != expectedCamera) throw new Exception("Assign camera");
            VerifyCameraOptions(expectedCamera);
            CameraZoomInput.Text = "5";
            OnCameraClick(AssignCamera, new RoutedEventArgs());
            if (SceneCamera.Read(_currentScene) != expectedCamera) throw new Exception("Invalid camera zoom");
            OnCameraClick(ClearCamera, new RoutedEventArgs());
            if (SceneCamera.Read(_currentScene) != SceneCamera.Default) throw new Exception("Clear camera");
            MoveHistory(false);
            if (SceneCamera.Read(_currentScene) != expectedCamera) throw new Exception("Undo camera reset");
            OnDeleteObjectClick(this, new RoutedEventArgs());
            if (ScenePlayer.Read(_currentScene).Id.HasValue) throw new Exception("Dangling player");
            if (SceneCamera.Read(_currentScene) != SceneCamera.Default) throw new Exception("Dangling camera");
            MoveHistory(false);
            if (ScenePlayer.Read(_currentScene) != expectedPlayer) throw new Exception("Undo player deletion");
            if (SceneCamera.Read(_currentScene) != expectedCamera) throw new Exception("Undo camera deletion");
            MovementKeysInput.Text = "W W S D";
            OnMovementKeysClick(ApplyMovementKeys, new RoutedEventArgs());
            if (SceneMovementKeys.Read(_currentScene) != "WASD") throw new Exception("Duplicate movement key accepted");
            MovementKeysInput.Text = "i j k l";
            OnMovementKeysClick(ApplyMovementKeys, new RoutedEventArgs());
            if (SceneMovementKeys.Read(_currentScene) != "IJKL") throw new Exception("Apply remapping");
            MoveHistory(false);
            if (SceneMovementKeys.Read(_currentScene) != "WASD") throw new Exception("Undo remapping");
            MoveHistory(true);
            if (SceneMovementKeys.Read(_currentScene) != "IJKL") throw new Exception("Redo remapping");
            OnMovementKeysClick(ResetMovementKeys, new RoutedEventArgs());
            if (SceneMovementKeys.Read(_currentScene) != "WASD") throw new Exception("Reset remapping");
            MoveHistory(false);
            if (SceneMovementKeys.Read(_currentScene) != "IJKL") throw new Exception("Undo reset remapping");

            if (!await SaveCurrentAsync()) throw new Exception("Save separate scene");
            try
            {
                await _projectService.CreateSceneAsync(project, "Вторая сцена");
                throw new Exception("Duplicate scene accepted");
            }
            catch (IOException) { }
            try
            {
                await _projectService.LoadSceneAsync(project, "../Main.forgeScene");
                throw new Exception("Scene path traversal accepted");
            }
            catch (ArgumentException) { }
            if (!await SwitchSceneAsync(() => _projectService.LoadMainSceneAsync(project)) ||
                _currentScene.SceneId != mainId || !_currentScene.Entities.Select(item => item.Id).SequenceEqual(mainEntities))
                throw new Exception("Main scene was overwritten");
            if (ScenePlayer.Read(_currentScene).Id.HasValue) throw new Exception("Player leaked across scenes");
            if (SceneCamera.Read(_currentScene) != SceneCamera.Default) throw new Exception("Camera leaked across scenes");
            if (SceneMovementKeys.Read(_currentScene) != "WASD") throw new Exception("Bindings leaked across scenes");
            if (!await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, "Вторая сцена.forgeScene")) ||
                _currentScene.SceneId != secondId || _currentScene.Entities.Single().Id != secondEntityId)
                throw new Exception("Reload separate scene");
            if (ScenePlayer.Read(_currentScene) != expectedPlayer) throw new Exception("Player persistence");
            if (SceneCamera.Read(_currentScene) != expectedCamera) throw new Exception("Camera persistence");
            if (SceneMovementKeys.Read(_currentScene) != "IJKL") throw new Exception("Binding persistence");
            if (SceneMovementKeys.HidUsage("WASD", 0) != 0x1A || SceneMovementKeys.HidUsage("IJKL", 3) != 0x0F || SceneMovementKeys.HidUsage("WASD", 7) != 0x4F)
                throw new Exception("USB HID movement usages");
            await ProjectService.SaveSceneGraphAsync(project, _currentScene, MessageGraph("Логика F5"), null);
            OnRunClick(this, new RoutedEventArgs());
            await Task.Delay(350);
            if (_runtimeService is null || _runtimeService.CaptureSnapshot().Single().Id != secondEntityId)
                throw new Exception("Preview must use the active scene");
            if (_runtimeService.ControlledName is null || _runtimeService.LogicStatus != "Логика F5")
                throw new Exception("Player without selection or F5 graph");
            OnPauseRuntimeClick(this, new RoutedEventArgs());
            _runtimeService.SetPreviewFocus(true);
            var remappedPreview = _runtimePreview ?? throw new Exception("Missing remapped preview");
            var position = _runtimeService.CaptureSnapshot().Single().Transform.PositionX;
            if (!remappedPreview.FollowingCamera || remappedPreview.CameraZoom != 1.5 ||
                Math.Abs(remappedPreview.CameraCenter.X - position) > 0.00001)
                throw new Exception("Initial camera focus");
            remappedPreview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.D });
            OnStepRuntimeClick(this, new RoutedEventArgs());
            if (_runtimeService.CaptureSnapshot().Single().Transform.PositionX != position)
                throw new Exception("Old key still active after remapping");
            remappedPreview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, PhysicalKey = PhysicalKey.L });
            OnStepRuntimeClick(this, new RoutedEventArgs());
            if (Math.Abs(_runtimeService.CaptureSnapshot().Single().Transform.PositionX - position - 240.5 / 60) > 0.00001)
                throw new Exception("Player speed or remapped physical key");
            if (Math.Abs(remappedPreview.CameraCenter.X - position - 240.5 / 60) > 0.00001)
                throw new Exception("Camera must follow native fixed step");
            remappedPreview.ToggleFollowCamera();
            if (remappedPreview.FollowingCamera) throw new Exception("Free camera mode");
            var freeCenter = remappedPreview.CameraCenter;
            remappedPreview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, PhysicalKey = PhysicalKey.L });
            remappedPreview.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Right });
            OnStepRuntimeClick(this, new RoutedEventArgs());
            if (Math.Abs(_runtimeService.CaptureSnapshot().Single().Transform.PositionX - position - 2 * 240.5 / 60) > 0.00001)
                throw new Exception("Arrow alternative after remapping");
            if (!remappedPreview.CameraCenter.Equals(freeCenter)) throw new Exception("Free camera moved with player");
            remappedPreview.ToggleFollowCamera();
            if (!remappedPreview.FollowingCamera || Math.Abs(remappedPreview.CameraCenter.X -
                _runtimeService.CaptureSnapshot().Single().Transform.PositionX) > 0.00001)
                throw new Exception("Resume camera follow");
            remappedPreview.Render(Array.Empty<RuntimeEntitySnapshot>());
            if (remappedPreview.FollowingCamera) throw new Exception("Missing camera target");
            remappedPreview.Render(_runtimeService.CaptureSnapshot());
            if (!remappedPreview.FollowingCamera) throw new Exception("Restored camera target");
            StopRuntime();
            // F6 portal transition opens a different runtime level without changing the editable scene.
            var authored = _currentScene!;
            var actor = SceneBox2D.Write(ForgeSceneTransform2D.Write(authored.Entities.Single(),
                new ForgeTransform2D(0, 0, 0, 1, 1)), new SceneBox2D(4, 4));
            var exit = SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                { Id = Guid.NewGuid(), Name = "Exit" }, new ForgeTransform2D(8, 0, 0, 1, 1)),
                new SceneBox2D(2, 20, IsTrigger: true, TriggerAction: 7, TargetScene: mainId));
            _currentScene = authored with { Entities = [actor, exit] };
            var draftWithPortal = _currentScene;
            try
            {
                OnRunClick(this, new RoutedEventArgs());
                OnPauseRuntimeClick(this, new RoutedEventArgs());
                var sourceWorld = _runtimeService ?? throw new Exception("F6 portal source failed to open");
                sourceWorld.SetPreviewFocus(true);
                sourceWorld.SetMovementKey(3, true);
                for (int tick = 0; tick < 10 && _runtimeScene?.SceneId != mainId; tick++)
                    OnStepRuntimeClick(this, new RoutedEventArgs());
                if (_runtimeScene?.SceneId != mainId) throw new Exception("F6 portal destination not reached");
                if (!_runtimePaused) throw new Exception("F6 portal lost pause");
                if (!ReferenceEquals(_currentScene, draftWithPortal)) throw new Exception("F6 portal changed editor scene");
                if (!_runtimeService!.CaptureSnapshot().Select(item => item.Id).SequenceEqual(mainRuntimeEntities))
                    throw new Exception("F6 portal did not recreate enabled destination entities");
            }
            finally
            {
                StopRuntime();
                _currentScene = authored;
            }
            // Presets create editable trigger objects in one undoable operation.
            CreateSceneEvent(4, null);
            var preset = _currentScene!.Entities[^1];
            if (SceneBox2D.Read(preset) is not { IsTrigger: true, TriggerAction: 4, TriggerAmount: 25 } ||
                !TriggerAmountPanel.IsVisible || PortalTargetPanel.IsVisible)
                throw new Exception("Damage preset and contextual inspector");
            MoveHistory(false);
            if (!_currentScene.Entities.Select(item => item.Id).SequenceEqual(authored.Entities.Select(item => item.Id)))
                throw new Exception("Undo event preset");
            CreateSceneEvent(7, mainId);
            if (SceneBox2D.Read(_currentScene.Entities[^1]) is not { IsTrigger: true, TriggerAction: 7 } portal ||
                portal.TargetScene != mainId || TriggerAmountPanel.IsVisible || !PortalTargetPanel.IsVisible)
                throw new Exception("Portal preset and contextual inspector");
            MoveHistory(false);
            // The final scene exercises authored frame editing, persistence and actual native Sprite2D updates.
            const string secondFrame = "Assets/Sprites/test2.png";
            File.Copy(target, Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, secondFrame));
            RefreshHierarchy(secondEntityId);
            RefreshSpriteAssets(asset);
            OnAnimationClick(AddAnimationFrame, new RoutedEventArgs());
            RefreshSpriteAssets(secondFrame);
            OnAnimationClick(AddAnimationFrame, new RoutedEventArgs());
            AnimationFps.Text = "60";
            AnimationLoop.IsChecked = false;
            OnAnimationClick(ApplyAnimation, new RoutedEventArgs());
            var clip = SceneSpriteAnimation.Read(_currentScene.Entities.Single()) ?? throw new Exception("Animation edit");
            if (!clip.Frames.SequenceEqual(new[] { asset, secondFrame }) || clip.FramesPerSecond != 60 || clip.Loop)
                throw new Exception("Animation fields");
            AnimationFps.Text = "61";
            OnAnimationClick(ApplyAnimation, new RoutedEventArgs());
            if (SceneSpriteAnimation.Read(_currentScene.Entities.Single())?.FramesPerSecond != 60)
                throw new Exception("Invalid animation rate accepted");
            if (SceneSpriteAnimation.IsFramePath("Assets/Sprites/../outside.png") ||
                SceneSpriteAnimation.IsFramePath("Assets/Sprites/" + new string('a', 512) + ".png"))
                throw new Exception("Unsafe animation path accepted");
            MoveHistory(false);
            if (SceneSpriteAnimation.Read(_currentScene.Entities.Single())?.FramesPerSecond != SceneSpriteAnimation.DefaultRate)
                throw new Exception("Animation undo");
            MoveHistory(true);
            if (!await SaveCurrentAsync()) throw new Exception("Animation save");
            var reloaded = await _projectService.LoadSceneAsync(project, "Вторая сцена.forgeScene");
            var savedClip = SceneSpriteAnimation.Read(reloaded.Entities.Single()) ?? throw new Exception("Animation reload");
            if (!savedClip.Frames.SequenceEqual(clip.Frames) || savedClip.FramesPerSecond != 60 || savedClip.Loop)
                throw new Exception("Animation persistence");
            using (var animated = new EngineRuntimeService(Path.GetDirectoryName(project.ProjectFilePath)!, reloaded.Entities))
            {
                animated.SetPaused(true);
                if (animated.CaptureSnapshot().Single().SpriteAssetPath != asset) throw new Exception("Animation first frame");
                // The native ABI rejects UpdateWorld while paused; failed updates must not advance animation.
                try
                {
                    animated.Update(0.1);
                    throw new Exception("Paused World accepted Update");
                }
                catch (InvalidOperationException error) when (error.Message.StartsWith("Forge_UpdateWorld failed (2):", StringComparison.Ordinal)) { }
                if (animated.CaptureSnapshot().Single().SpriteAssetPath != asset) throw new Exception("Paused animation advanced");
                animated.Step();
                if (animated.CaptureSnapshot().Single().SpriteAssetPath != secondFrame) throw new Exception("Native animation step");
                animated.Step();
                if (animated.CaptureSnapshot().Single().SpriteAssetPath != secondFrame) throw new Exception("Nonloop animation end");
            }
            // A fresh running World must advance using actual native fixed steps, not elapsed wall time.
            using (var animated = new EngineRuntimeService(Path.GetDirectoryName(project.ProjectFilePath)!, reloaded.Entities))
            {
                var animationUpdate = animated.Update(0.1);
                if (animationUpdate.StepsExecuted == 0 || animated.CaptureSnapshot().Single().SpriteAssetPath != secondFrame)
                    throw new Exception("Running animation update");
            }
            var loopCursor = new SpriteAnimationCursor(new SceneSpriteAnimation([asset, secondFrame], 30, true));
            loopCursor.Advance(1);
            if (loopCursor.Current != asset) throw new Exception("Animation fractional phase");
            loopCursor.Advance(1);
            if (loopCursor.Current != secondFrame) throw new Exception("Animation frame timing");
            loopCursor.Advance(2);
            if (loopCursor.Current != asset) throw new Exception("Animation loop");
            // Direction and ping-pong are independent, preserved across undo and save/reload.
            RefreshHierarchy(secondEntityId);
            AnimationReverse.IsChecked = AnimationPingPong.IsChecked = true;
            OnAnimationClick(ApplyAnimation, new RoutedEventArgs());
            var alternate = _currentScene!.Entities.Single();
            if (SceneSpriteAnimation.Read(alternate) is not { Reverse: true, PingPong: true, Loop: false } ||
                alternate.Components.Single(c => c.TypeId == SceneSpriteAnimation.TypeId).SchemaVersion != 3 ||
                SceneSpriteAnimation.EditorSprite(alternate) != secondFrame)
                throw new Exception("Animation direction options");
            MoveHistory(false);
            if (SceneSpriteAnimation.Read(_currentScene!.Entities.Single()) is not { Reverse: false, PingPong: false })
                throw new Exception("Animation direction undo");
            MoveHistory(true);
            if (!await SaveCurrentAsync()) throw new Exception("Animation direction save");
            var reversed = await _projectService.LoadSceneAsync(project, "Вторая сцена.forgeScene");
            if (SceneSpriteAnimation.Read(reversed.Entities.Single()) is not { Reverse: true, PingPong: true, Loop: false })
                throw new Exception("Animation direction reload");
            var directionPrefab = await _projectService.CreatePrefabAsync(project, "Direction test", reversed.Entities.Single());
            if (SceneSpriteAnimation.Read(await _projectService.InstantiatePrefabAsync(project, directionPrefab)) is not { Reverse: true, PingPong: true })
                throw new Exception("Animation direction prefab");
            var clipPreview = new AnimationPreviewWindow(Path.GetDirectoryName(project.ProjectFilePath)!, SceneSpriteAnimation.Read(reversed.Entities.Single())!);
            clipPreview.Show(this);
            if (clipPreview.CurrentFrame != secondFrame) throw new Exception("Animation preview initial frame");
            clipPreview.Advance(1);
            if (clipPreview.CurrentFrame != asset || !PreviewAnimation.IsEnabled) throw new Exception("Animation preview step");
            clipPreview.Close();
            using (var animated = new EngineRuntimeService(Path.GetDirectoryName(project.ProjectFilePath)!, reversed.Entities))
            {
                animated.SetPaused(true);
                foreach (string expected in new[] { secondFrame, asset, secondFrame, secondFrame })
                {
                    if (animated.CaptureSnapshot().Single().SpriteAssetPath != expected)
                        throw new Exception("Native reverse ping-pong playback");
                    animated.Step();
                }
            }
            const string thirdFrame = "Assets/Sprites/test3.png";
            var alternating = new SpriteAnimationCursor(new SceneSpriteAnimation([asset, secondFrame, thirdFrame], 60, true, false, true));
            foreach (string expected in new[] { asset, secondFrame, thirdFrame, secondFrame, asset, secondFrame })
            {
                if (alternating.Current != expected) throw new Exception("Ping-pong endpoint timing");
                alternating.Advance(1);
            }
            var single = new SpriteAnimationCursor(new SceneSpriteAnimation([asset], 60, true, true, true, true));
            single.Advance(uint.MaxValue, true);
            if (single.Current != asset) throw new Exception("Single-frame ping-pong");
            var motion = new SpriteAnimationCursor(new SceneSpriteAnimation([asset, secondFrame, thirdFrame], 60, true, true, true, true));
            motion.Advance(1, true);
            if (motion.Current != secondFrame) throw new Exception("Reverse motion playback");
            motion.Advance(1, false);
            if (motion.Current != thirdFrame) throw new Exception("Reverse motion rest frame");
            OnAnimationLibraryClick(DuplicateAnimationClip, new RoutedEventArgs());
            var library = SceneAnimationLibrary.Read(_currentScene!.Entities.Single())!;
            if (library.Clips.Length != 2 || library.DefaultId != SceneAnimationLibrary.LegacyId ||
                _animationClipId == library.DefaultId || _animationClipId is null)
                throw new Exception("Clip duplication UI");
            Guid duplicatedId = _animationClipId.Value;
            AnimationClipName.Text = "Второй";
            OnAnimationLibraryClick(RenameAnimationClip, new RoutedEventArgs());
            OnAnimationLibraryClick(MovingAnimationClip, new RoutedEventArgs());
            if (SceneAnimationLibrary.Read(_currentScene.Entities.Single())?.MovingId != duplicatedId)
                throw new Exception("Movement binding UI");
            MoveHistory(false);
            if (SceneAnimationLibrary.Read(_currentScene.Entities.Single())?.MovingId is not null)
                throw new Exception("Movement binding undo");
            MoveHistory(true);
            if (SceneAnimationLibrary.Read(_currentScene.Entities.Single())?.MovingId != duplicatedId)
                throw new Exception("Movement binding redo");
            OnAnimationLibraryClick(DefaultAnimationClip, new RoutedEventArgs());
            if (SceneAnimationLibrary.Read(_currentScene.Entities.Single()) is not { MovingId: null } selectedLibrary || selectedLibrary.DefaultId != duplicatedId)
                throw new Exception("Clip default UI");
            MoveHistory(false);
            if (SceneAnimationLibrary.Read(_currentScene.Entities.Single())?.DefaultId != SceneAnimationLibrary.LegacyId)
                throw new Exception("Clip default undo");
            MoveHistory(true);
            if (!await SaveCurrentAsync()) throw new Exception("Clip library UI save");
            var loadedLibrary = SceneAnimationLibrary.Read((await _projectService.LoadSceneAsync(project, "Вторая сцена.forgeScene")).Entities.Single());
            if (loadedLibrary?.DefaultId != duplicatedId || loadedLibrary.Find(duplicatedId)?.Name != "Второй")
                throw new Exception("Clip library UI persistence");
            if (!await SwitchSceneAsync(() => _projectService.LoadMainSceneAsync(project)))
                throw new Exception("Return to Main");
            if (Environment.GetEnvironmentVariable("FORGE_TEST_NATIVE_PREVIEW") == "1")
            {
                // The PNG assignment above changed the scene. Complete the save before returning home.
                if (!await SaveCurrentAsync()) throw new Exception("Test scene save failed");
                OnCloseProjectClick(this, new RoutedEventArgs());
                if (!GpuCheckButton.IsVisible || _currentProject is not null) throw new Exception("GPU launcher unavailable");
                StartGpuCheck.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(1300);
                var check = _runtimePreview ?? throw new Exception("GPU check failed: " + GpuCheckMessage.Text);
                if (!check.IsNativeRendererVisible || !check.UploadedImage || check.SubmittedSprites != 3)
                    throw new Exception("GPU sample scene failed");
                var checkPath = _gpuCheckFolder!.FullName;
                check.Close();
                await Task.Delay(200);
                if (Directory.Exists(checkPath) || _runtimeService is not null || _currentProject is not null)
                    throw new Exception("GPU sample cleanup failed");
                StartGpu3DCheck.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(1300);
                var meshCheck = _runtimePreview ?? throw new Exception("GPU 3D check failed: " + GpuCheckMessage.Text);
                if (!meshCheck.IsNativeRendererVisible || meshCheck.SubmittedMeshIndices != new GpuMeshDemo().Indices.Length ||
                    meshCheck.SubmittedSprites != 0 || meshCheck.NativeMeshFrames < 2)
                    throw new Exception("GPU 3D sample geometry or animated frame submission");
                var meshPath = _gpuCheckFolder!.FullName;
                meshCheck.ToggleNativePreview();
                await Task.Delay(100);
                if (meshCheck.IsNativeRendererVisible) throw new Exception("GPU 3D fallback to 2D");
                meshCheck.Close();
                await Task.Delay(200);
                if (Directory.Exists(meshPath) || _runtimeService is not null || _currentProject is not null)
                    throw new Exception("GPU 3D sample cleanup failed");
                Console.WriteLine("GPU 3D diagnostic: actual window, animated indexed mesh, 2D fallback and temporary cleanup PASS");
                await VerifyGpuTileRegionsAsync(Path.Combine(root.FullName,"GpuTileRegions"));
                await VerifyGpuStaticRegionsAsync(Path.Combine(root.FullName,"GpuStaticRegions"));
            }
            await VerifyExampleAsync(root);
            result = 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); }
        finally
        {
            root.Delete(true);
            Environment.Exit(result);
        }
    }
}
