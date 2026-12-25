using Avalonia.Controls;
using Avalonia.VisualTree;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Plays the staged garden through real native movement, collision, sorting, pickup and exit; checks both preview paths.</summary>
    private async Task VerifyGardenExampleAsync(DirectoryInfo root)
    {
        string template = Path.GetFullPath("samples/2D-Demo");
        var originals = Directory.GetFiles(template, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Сад кристаллов", template, gardenExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var player = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var trees = scene.Entities.Where(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/Garden-Tree.png").ToArray();
        var left = trees.MinBy(e => ForgeSceneTransform2D.Read(e).PositionX)!;
        var pickups = scene.Entities.Where(e => SceneBox2D.Read(e) is { TriggerAction: 1 }).ToArray();
        var goal = scene.Entities.Single(e => SceneBox2D.Read(e) is { TriggerAction: 3 });
        var tiles = SceneTileMap.Read(scene);
        if (!SceneDepthSort.Read(scene) || trees.Length != 2 || pickups.Length != 2 ||
            SceneSpritePresentation.Read(left)?.SortOffsetY != 64 || SceneSpritePresentation.Read(player)?.SortOffsetY != 15 ||
            SceneBox2D.Read(left) is not { Width: 20, Height: 12, OffsetY: 31 } ||
            tiles.Cells.Count != 118 || tiles.Cells.Count(c => c.Solid) != 40 ||
            !tiles.HasBackground || !tiles.HasForeground || tiles.Assets.Count() != 1 ||
            SceneHud.Read(scene).Texts.Count(t => t.Binding?.Source == HudValueSource.Collected) != 1)
            throw new Exception("Garden template authored content");
        var prefab = _projectService.ListPrefabFiles(project).Single(name => name.StartsWith("GardenTree", StringComparison.Ordinal));
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (instance.Id == left.Id || SceneBox2D.Read(instance) != SceneBox2D.Read(left) ||
            SceneSpritePresentation.Read(instance) != SceneSpritePresentation.Read(left))
            throw new Exception("Garden tree prefab lost collision or depth baseline");

        byte[] source = File.ReadAllBytes(scene.SceneFilePath);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var playerSettings = ScenePlayer.Read(scene);
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, player, playerSettings.Speed,
            SceneMovementKeys.Read(scene), hud: SceneHud.Read(scene), tileMap: tiles, depthSort: SceneDepthSort.Read(scene));
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            world.SetPreviewFocus(true);
            ForgeTransform2D Pose() => world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            void Move(int key, int ticks)
            {
                world.SetMovementKey(key, true);
                for (int tick = 0; tick < ticks; tick++) world.Step();
                world.SetMovementKey(key, false);
                preview.Render(world.CaptureSnapshot());
            }
            // Canvas child order is the actual Avalonia draw order, not merely a sorted fixture.
            bool PlayerInFront()
            {
                var canvas = preview.GetVisualDescendants().OfType<Canvas>()
                    .Single(c => c.Children.OfType<Border>().Any(b => Equals(b.Tag, player.Id)));
                var actors = canvas.Children.OfType<Border>().Where(b => Equals(b.Tag, left.Id) || Equals(b.Tag, player.Id)).ToArray();
                if (actors.Length != 2 || !actors[0].Bounds.Intersects(actors[1].Bounds))
                    throw new Exception("Garden depth demo sprites did not overlap");
                return Equals(actors[^1].Tag, player.Id);
            }
            Move(3, 45); // x = -129; y = -84, behind the left canopy.
            await Task.Delay(45);
            if (Math.Abs(Pose().PositionX + 129) > 2 || PlayerInFront()) throw new Exception("Robot did not draw behind canopy");
            CaptureTestWindow(preview, "garden-behind-tree");
            Move(0, 20); // first crystal above tree
            if (world.CollectedCount != 1) throw new Exception("First garden crystal not collected");
            Move(2, 80); // try walking through the tree trunk
            if (Pose().PositionY > -6 || Pose().PositionY < -40) throw new Exception("Garden trunk did not block player at feet");
            Move(3, 22); // x = -63, around trunk
            var y = Pose().PositionY;
            Move(2, (int)Math.Round((42 - y) / 3));
            Move(1, 22); // x = -129, in front of left tree
            await Task.Delay(45);
            if (Math.Abs(Pose().PositionY - 42) > 2 || !PlayerInFront()) throw new Exception("Robot did not draw in front of tree");
            CaptureTestWindow(preview, "garden-in-front-of-tree");
            // Collect the second crystal on the lower path, then walk to the exit.
            Move(2, 20); // y = 102
            Move(3, 100); // x = 171, passes second crystal at 128
            if (world.CollectedCount != 2) throw new Exception("Second garden crystal not collected");
            Move(3, 29); // x = 258
            Move(0, 34); // reach beacon
            if (!world.GameWon || world.CollectedCount != world.GoalCount ||
                world.CaptureSnapshot().Any(e => pickups.Any(p => p.Id == e.Id)) ||
                !preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == EditorLocalization.Get("GardenCount") + "2"))
                throw new Exception("Garden victory, pickup disappearance or live HUD did not work");
        }
        finally { preview.Close(); world.Dispose(); }

        // Standalone player uses its own scene loader; make sure the setting, tiled scene and HUD survive that entry point.
        var game = RuntimePreviewWindow.OpenGame(project.ProjectFilePath, Path.Combine(root.FullName, "GardenSaves"));
        try
        {
            game.Show();
            for (int i = 0; i < 80 && !game.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == scene.Name); i++)
                await Task.Delay(50);
            if (!game.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == scene.Name) ||
                !game.GetVisualDescendants().OfType<TileMapCanvas>().Select(c => c.Foreground).SequenceEqual([false, true]))
                throw new Exception("Garden standalone scene not loaded");
            CaptureTestWindow(game, "garden-standalone");
        }
        finally { game.Close(); }
        if (!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Garden runtime changed authored files or source template");
        Console.WriteLine("2.5D crystal garden: tile atlas, prefab, actual overlapping draw order behind/in front, feet collision, pickups, victory, HUD and standalone load PASS");
    }
}
