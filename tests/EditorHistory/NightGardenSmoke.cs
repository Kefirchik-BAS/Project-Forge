using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Checks an independent playable dusk project, four real sources, graph/HUD control and moving lantern.</summary>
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
        var hud = SceneHud.Read(scene);
        if (!SceneDepthSort.Read(scene) || SceneLighting2D.Ambient(scene) != 22 ||
            scene.Entities.Count(e => SceneLighting2D.Read(e).HasValue) != 4 ||
            scene.Entities.Count(e => SceneShadow2D.Read(e).HasValue) != 2 ||
            SceneLighting2D.Read(player) is not { Radius: 155, Intensity: 100 } ||
            SceneLighting2D.Read(left) is not { Rgb: 0xFFC17A } || SceneLighting2D.Read(right) is not { Rgb: 0x7FCBFF } ||
            hud.Buttons.Length != 2 || !_projectService.ListPrefabFiles(project).Any(f => f.StartsWith("NightLamp", StringComparison.Ordinal)))
            throw new Exception("Night garden scene content");
        var prefab = _projectService.ListPrefabFiles(project).Single(name => name.StartsWith("NightLamp", StringComparison.Ordinal));
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        var treePrefab = _projectService.ListPrefabFiles(project).Single(name => name.StartsWith("NightTree", StringComparison.Ordinal));
        if (SceneShadow2D.Read(await _projectService.InstantiatePrefabAsync(project, treePrefab)) != new ShadowBox2D(22, 38, 0, 32))
            throw new Exception("Night garden shadow tree prefab");
        if (instance.Id == left.Id || SceneLighting2D.Read(instance) != SceneLighting2D.Read(left))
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
            LightSource2D[] Lights() => world.CaptureLights(world.CaptureSnapshot());
            int[] Tints() => posts.Select(post => world.CaptureSnapshot().Single(e => e.Id == post.Id).Presentation!.Value.TintRgb).ToArray();
            Step(1);
            if (Value() != 1 || Lights().Length != 4 || !Tints().SequenceEqual(new[] { 0xFFD49A, 0x9ACBFF }) || world.CaptureShadowCasters(world.CaptureSnapshot()).Length != 2 ||
                !preview.GetVisualDescendants().OfType<Image>().Any(i => Equals(i.Tag, "forge.light-overlay")))
                throw new Exception("Night garden lights did not start");
            await Task.Delay(100);
            CaptureTestWindow(preview, "night-garden-lamps-on");
            var stop = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[1].Id);
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Step(1);
            if (Value() != 0 || Lights().Length != 2 || !Tints().SequenceEqual(new[] { 0x505050, 0x505050 }) || world.CaptureSnapshot().Where(e => e.Id == left.Id || e.Id == right.Id).Any(e => e.Visible))
                throw new Exception("Night garden lamp masking");
            await Task.Delay(100);
            CaptureTestWindow(preview, "night-garden-lamps-off");
            var before = world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            world.SetMovementKey(3, true); Step(15); world.SetMovementKey(3, false);
            var after = world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            if (after.PositionX <= before.PositionX || !Lights().Any(light => Math.Abs(light.X - after.PositionX) < .001 && Math.Abs(light.Y - after.PositionY) < .001))
                throw new Exception("Player lantern did not follow live pose");
            if (!world.SetGraphKey("F", true)) throw new Exception("Night light key not bound");
            Step(1);
            if (Value() != 1 || Lights().Length != 4 || !Tints().SequenceEqual(new[] { 0xFFD49A, 0x9ACBFF }) || world.InspectLogic()?.Error is not null ||
                !preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == EditorLocalization.Get("NightLightsStatus") + ": 1"))
                throw new Exception("Night garden restart key or HUD");
        }
        finally { preview.Close(); world.Dispose(); }
        var game = RuntimePreviewWindow.OpenGame(project.ProjectFilePath, Path.Combine(root.FullName, "NightGardenSaves"));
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
            await Task.Delay(100);
            CaptureTestWindow(game, "night-garden-standalone");
        }
        finally { game.Close(); }
        if (!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Night garden changed source project or saved scene");
        Console.WriteLine("Night garden: ambient, four live lights, moving lantern, graph HUD stop/restart, prefab, standalone and source isolation PASS");
    }
}
