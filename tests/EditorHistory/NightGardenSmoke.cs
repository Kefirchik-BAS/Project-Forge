using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Checks an independent playable dusk project, four real sources, rotating spotlight, graph/HUD control and export.</summary>
    private async Task VerifyNightGardenAsync(DirectoryInfo root)
    {
        string template = Path.GetFullPath("samples/2D-Demo");
        var originals = Directory.GetFiles(template, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Ночной сад", template, nightGardenExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var player = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var left = scene.Entities.Single(e => e.Name == EditorLocalization.Get("NightWarmLamp"));
        var right = scene.Entities.Single(e => e.Name == EditorLocalization.Get("NightCoolLamp"));
        var posts = scene.Entities.Where(e => e.Name == EditorLocalization.Get("NightPost")).OrderBy(e => ForgeSceneTransform2D.Read(e).PositionX).ToArray();
        if (posts.Length != 2 || posts.Any(p => SceneSpritePresentation.Read(p)?.BlendMode != 1) || SceneSpritePresentation.Read(posts[0])?.TintRgb != 0xFFD49A ||
            SceneSpritePresentation.Read(posts[1])?.TintRgb != 0x9ACBFF ||
            ForgeSceneSprite2D.ReadAssetPath(posts[0]) != ForgeSceneSprite2D.ReadAssetPath(posts[1]))
            throw new Exception("Night garden posts do not share one tinted asset");
        var graph = await ProjectService.LoadSceneGraphAsync(project, scene) ?? throw new Exception("Night garden graph missing");
        var status = graph.Document.Variables.Single(v => v.Name == EditorLocalization.Get("NightLightsStatus")).Id;
        var angle = graph.Document.Variables.Single(v => v.Name == EditorLocalization.Get("NightConeStatus")).Id;
        var radius = graph.Document.Variables.Single(v => v.Name == EditorLocalization.Get("NightRadiusStatus")).Id;
        if(graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetLightRadius)!=1 ||
           graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetLightColor)!=2 ||
           graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetLightTint)!=2)
            throw new Exception("Night garden light preset graph missing");
        if(graph.Document.Nodes.Count(n => n.NodeTypeId == GraphNodeTypes.SetLightCone) != 1)
            throw new Exception("Night garden cone graph missing");
        var hud = SceneHud.Read(scene);
        if (!SceneDepthSort.Read(scene) || SceneLighting2D.Ambient(scene) != 22 ||
            scene.Entities.Count(e => SceneLighting2D.Read(e).HasValue) != 4 ||
            scene.Entities.Count(e => SceneShadow2D.Read(e).HasValue) != 2 ||
            SceneLighting2D.Read(player) is not { Radius: 155, Intensity: 100 } ||
            SceneLighting2D.Read(left) is not { Rgb: 0xFFC17A, ConeDegrees: 100 } ||
            SceneDecorBehaviour.Read(left) != new SceneDecorBehaviour("rotate", 45, 0) ||
            SceneLighting2D.Read(right) is not { Rgb: 0x7FCBFF, ConeDegrees: 360 } || SceneDecorBehaviour.Read(right).HasValue ||
            hud.Buttons.Length != 4 || !_projectService.ListPrefabFiles(project).Any(f => f.StartsWith("NightLamp", StringComparison.Ordinal)))
            throw new Exception("Night garden scene content");
        var prefab = _projectService.ListPrefabFiles(project).Single(name => name.StartsWith("NightLamp", StringComparison.Ordinal));
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        var treePrefab = _projectService.ListPrefabFiles(project).Single(name => name.StartsWith("NightTree", StringComparison.Ordinal));
        if (SceneShadow2D.Read(await _projectService.InstantiatePrefabAsync(project, treePrefab)) != new ShadowBox2D(22, 38, 0, 32))
            throw new Exception("Night garden shadow tree prefab");
        if (instance.Id == left.Id || SceneLighting2D.Read(instance) != SceneLighting2D.Read(left) ||
            SceneDecorBehaviour.Read(instance) != SceneDecorBehaviour.Read(left) ||
            ForgeSceneTransform2D.Read(instance) != ForgeSceneTransform2D.Read(left))
            throw new Exception("Night garden light prefab lost its settings");
        byte[] source = File.ReadAllBytes(scene.SceneFilePath);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, player, ScenePlayer.Read(scene).Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled, hud: hud, tileMap: SceneTileMap.Read(scene),
            depthSort: SceneDepthSort.Read(scene), ambientLight: SceneLighting2D.Ambient(scene));
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            world.SetPreviewFocus(true);
            void Step(int count)
            {
                for (int tick = 0; tick < count; tick++) world.Step();
                preview.Render(world.CaptureSnapshot());
            }
            int Value() => world.InspectLogic()!.Variables.Single(v => v.Id == status).Value;
            int Angle() => world.InspectLogic()!.Variables.Single(v => v.Id == angle).Value;
            int Radius() => world.InspectLogic()!.Variables.Single(v => v.Id == radius).Value;
            bool RadiusHud(int value) => preview.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible && t.Text==EditorLocalization.Get("NightRadiusStatus")+": "+value);
            var lampPose=ForgeSceneTransform2D.Read(left);
            LightSource2D Warm() => Lights().Single(light=>light.X==lampPose.PositionX && light.Y==lampPose.PositionY);
            LightSource2D[] Lights() => world.CaptureLights(world.CaptureSnapshot());
            int[] Tints() => posts.Select(post => world.CaptureSnapshot().Single(e => e.Id == post.Id).Presentation!.Value.TintRgb).ToArray();
            Step(1);
            if (Value() != 1 || Angle() != 100 || Radius()!=195 || !RadiusHud(195) || Lights().Length != 4 || !Tints().SequenceEqual(new[] { 0xFFD49A, 0x9ACBFF }) || world.CaptureShadowCasters(world.CaptureSnapshot()).Length != 2 ||
                !preview.GetVisualDescendants().OfType<Image>().Any(i => Equals(i.Tag, "forge.light-overlay")))
                throw new Exception("Night garden lights did not start");
            await Task.Delay(100);
            CaptureTestWindow(preview, "night-garden-lamps-on");
            // Isolate the warm light's contribution: its 90° turn exchanges two equally distant samples.
            LightSource2D Spot() => Lights().Single(light => light.Settings.ConeDegrees == 100);
            var firstSpot = Spot();
            var view = new Rect(firstSpot.X - 320, firstSpot.Y - 200, 640, 400);
            var lightMap = new LightMap2D();
            byte Alpha(byte[] mask, int x, int y) => mask[((50 + y) * LightMap2D.Width + 80 + x) * 4 + 3];
            byte[] initialMask = lightMap.Get(view, 0, [firstSpot])!;
            if (Alpha(initialMask, 10, 0) >= 200 || Alpha(initialMask, 0, 10) != 255)
                throw new Exception("Night spotlight initial orientation");
            Step(120);
            var swept = Spot();
            var secondMask = lightMap.Get(view, 0, [swept])!;
            if (Math.Abs(swept.RotationDegrees - firstSpot.RotationDegrees - 90) > .01 ||
                swept.X != firstSpot.X || swept.Y != firstSpot.Y ||
                Alpha(secondMask, 10, 0) != 255 || Alpha(secondMask, 0, 10) >= 200 ||
                Lights().Where(light => light.Settings.ConeDegrees == 360).Any(light => light.RotationDegrees != 0))
                throw new Exception("Night spotlight did not sweep the actual light mask");
            await Task.Delay(100);
            CaptureTestWindow(preview, "night-garden-spotlight-swept");
            // Toggle via physical key, then restore from the real HUD button. The underlying rotation keeps running.
            if(!world.SetGraphKey("H",true)) throw new Exception("Night cone key not bound");
            Step(1); world.SetGraphKey("H",false);
            if(Angle()!=360 || Lights().Any(light=>light.Settings.ConeDegrees!=360) ||
               Lights().Any(light=>light.RotationDegrees!=0) ||
               !preview.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible && t.Text==EditorLocalization.Get("NightConeStatus")+": 360"))
                throw new Exception("Night garden radial toggle or HUD");
            // Test the profile while radial so equal world samples prove radius and RGB/tint pixel changes.
            var profileButton=preview.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag && tag==hud.Buttons[3].Id);
            var normal=Warm();var baselineOthers=Lights().Where(l=>l.X!=normal.X || l.Y!=normal.Y).ToArray();
            var warmMask=lightMap.Get(view,0,[normal])!;
            if(!world.SetGraphKey("J",true))throw new Exception("Night profile key not bound");
            Step(1);world.SetGraphKey("J",false);
            var violet=Warm();var violetMask=lightMap.Get(view,0,[violet])!;
            int center=(50*LightMap2D.Width+80)*4;
            if(Radius()!=280||!RadiusHud(280)||Angle()!=360||Value()!=1||
               violet.Settings!=(normal.Settings with {Radius=280,Rgb=0x805CE8,Tint=70})||
               violet.RotationDegrees!=0||!baselineOthers.SequenceEqual(Lights().Where(l=>l.X!=normal.X||l.Y!=normal.Y))||
               warmMask[center]<=warmMask[center+2]||violetMask[center]>=violetMask[center+2]||
               Alpha(warmMask,55,0)!=255||Alpha(violetMask,55,0)>=255)
                throw new Exception("Night garden profile did not alter actual RGBA or changed independent fields");
            await Task.Delay(100);CaptureTestWindow(preview,"night-garden-violet-profile");
            profileButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Step(1);
            if(Radius()!=195||!RadiusHud(195)||Warm().Settings!=normal.Settings||Angle()!=360||Value()!=1)
                throw new Exception("Night garden warm profile restore");
            var coneButton = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[2].Id);
            coneButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Step(1);
            if(Angle()!=100 || Math.Abs(Spot().RotationDegrees - world.CaptureSnapshot().Single(e=>e.Id==left.Id).Transform.RotationDegrees)>.001 ||
               !preview.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible && t.Text==EditorLocalization.Get("NightConeStatus")+": 100"))
                throw new Exception("Night garden cone restore from HUD");
            var stop = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[1].Id);
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Step(1);
            if (Value() != 0 || Lights().Length != 2 || !Tints().SequenceEqual(new[] { 0x505050, 0x505050 }) || world.CaptureSnapshot().Where(e => e.Id == left.Id || e.Id == right.Id).Any(e => e.Visible))
                throw new Exception("Night garden lamp masking");
            await Task.Delay(100);
            CaptureTestWindow(preview, "night-garden-lamps-off");
            // The cone graph is valid even while the lamp is hidden and never shows the lamp itself.
            coneButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Step(1);
            if(Angle()!=360 || Value()!=0 || Lights().Length!=2)
                throw new Exception("Night cone changed hidden light visibility");
            profileButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Step(1);
            if(Radius()!=280||!RadiusHud(280)||Angle()!=360||Value()!=0||Lights().Length!=2||
               !Tints().SequenceEqual(new[]{0x505050,0x505050}))
                throw new Exception("Night profile changed hidden light visibility");
            var before = world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            world.SetMovementKey(3, true); Step(15); world.SetMovementKey(3, false);
            var after = world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            if (after.PositionX <= before.PositionX || !Lights().Any(light => Math.Abs(light.X - after.PositionX) < .001 && Math.Abs(light.Y - after.PositionY) < .001))
                throw new Exception("Player lantern did not follow live pose");
            if (!world.SetGraphKey("F", true)) throw new Exception("Night light key not bound");
            Step(1);
            if (Value() != 1 || Angle()!=360 || Radius()!=280 || !RadiusHud(280) ||
                Warm().Settings is not {Radius:280,Rgb:0x805CE8,Tint:70,Intensity:86,ConeDegrees:360} || Lights().Length != 4 || Lights().Any(light=>light.Settings.ConeDegrees!=360) || !Tints().SequenceEqual(new[] { 0xFFD49A, 0x9ACBFF }) || world.InspectLogic()?.Error is not null ||
                !preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == EditorLocalization.Get("NightLightsStatus") + ": 1"))
                throw new Exception("Night garden restart key or HUD");
        }
        finally { preview.Close(); world.Dispose(); }
        // Exercise the real export service, then open its exported project through the standalone runtime.
        string fixture = Path.Combine(root.FullName, "Night garden runtime fixture");
        string output = Path.Combine(root.FullName, "Night garden export");
        Directory.CreateDirectory(Path.Combine(fixture, "Engine"));
        Directory.CreateDirectory(Path.Combine(fixture, "Editor"));
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(fixture, "Project Forge.exe"), "fixture");
        File.WriteAllText(Path.Combine(fixture, "Engine", "forge_abi.dll"), "fixture");
        File.WriteAllText(Path.Combine(fixture, "Engine", "runtime-files.txt"), "");
        string exe = await ProjectService.ExportGameAsync(fixture, output, project, scene);
        var exported = await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!, "Data", "Project.forgeproj"));
        var exportedScene = await _projectService.LoadMainSceneAsync(exported);
        var exportedSpot = exportedScene.Entities.Single(e => e.Id == left.Id);
        if (SceneLighting2D.Read(exportedSpot) != SceneLighting2D.Read(left) ||
            SceneDecorBehaviour.Read(exportedSpot) != SceneDecorBehaviour.Read(left) ||
            ForgeSceneTransform2D.Read(exportedSpot) != ForgeSceneTransform2D.Read(left) ||
            (await ProjectService.ReadSceneGraphSourceAsync(exported, exportedScene))?.Digest != graph.Digest)
            throw new Exception("Night garden exported spotlight or graph changed");
        var game = RuntimePreviewWindow.OpenGame(exported.ProjectFilePath, Path.Combine(root.FullName, "NightGardenSaves"));
        try
        {
            game.Show();
            for (int i = 0; i < 80 && !game.GetVisualDescendants().OfType<Image>().Any(image => Equals(image.Tag, "forge.light-overlay")); i++)
                await Task.Delay(50);
            if (!game.GetVisualDescendants().OfType<Image>().Any(image => Equals(image.Tag, "forge.light-overlay")) ||
                !game.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == scene.Name))
                throw new Exception("Night garden standalone lighting not loaded");
            var stop = game.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[1].Id);
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 40 && !game.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible &&
                t.Text == EditorLocalization.Get("NightLightsStatus") + ": 0"); i++) await Task.Delay(50);
            if (!game.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible &&
                t.Text == EditorLocalization.Get("NightLightsStatus") + ": 0"))
                throw new Exception("Night garden standalone HUD switch");
            var mode = game.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[2].Id);
            mode.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<40 && !game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible &&
                t.Text==EditorLocalization.Get("NightConeStatus")+": 360");i++) await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible &&
                t.Text==EditorLocalization.Get("NightConeStatus")+": 360"))
                throw new Exception("Night garden standalone cone graph");
            var profile=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag && tag==hud.Buttons[3].Id);
            profile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<40&&!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==EditorLocalization.Get("NightRadiusStatus")+": 280");i++)
                await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==EditorLocalization.Get("NightRadiusStatus")+": 280"))
                throw new Exception("Night garden standalone profile graph");
            var turnOn=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag && tag==hud.Buttons[0].Id);
            turnOn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<40&&!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==EditorLocalization.Get("NightLightsStatus")+": 1");i++)await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==EditorLocalization.Get("NightLightsStatus")+": 1"))
                throw new Exception("Night garden standalone profile restart");
            await Task.Delay(100);
            CaptureTestWindow(game, "night-garden-standalone");
        }
        finally { game.Close(); }
        if (!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Night garden changed source project or saved scene");
        Console.WriteLine("Night garden: ambient, four live lights, rotating cone RGBA, moving lantern, graph HUD cone/profile/stop/restart, prefab, export/standalone and source isolation PASS");
    }
}
