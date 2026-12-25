using ProjectForge.GameUI;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds a complete editable 2.5D pickup-and-exit garden inside the staged robot project.</summary>
    private async Task BuildGardenExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var originalRobot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var crystals = scene.Entities.Where(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/crystal.png").ToArray();
        var beacon = scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/beacon.png");
        if (scene.Entities.Length != 4 || crystals.Length != 2)
            throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string atlas = "Assets/Sprites/Garden-Atlas.png", treeAsset = "Assets/Sprites/Garden-Tree.png";
        WriteGardenAtlas(directory, atlas);
        WriteGardenTree(directory, treeAsset);

        var cells = new List<TileCell>();
        var atlasSize = new Avalonia.PixelSize(256, 64);
        TileSourceRect Region(int index) => TileSourceRect.FromGrid(atlasSize, 4, 1, index, 0);
        var grass = Region(0); var path = Region(1); var fence = Region(2); var arch = Region(3);
        for (int y = -4; y <= 4; y++)
        for (int x = -6; x <= 6; x++)
        {
            bool border = x == -6 || x == 6 || y == -4 || y == 4;
            cells.Add(new TileCell(x, y, atlas, border, Region: border ? fence : y == 0 || x == -3 || x == 3 ? path : grass));
        }
        // A non-colliding overhead arch is drawn after all depth-sorted actors.
        cells.Add(new TileCell(0, 0, atlas, Layer: 2, Region: arch));

        var player = SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot with { Name = EditorLocalization.Get("GardenRobot") },
            new ForgeTransform2D(-264, -84, 0, .75, .75)), new SceneBox2D(28, 22, OffsetY: 10));
        player = (SceneSpritePresentation.Default with { SortOffsetY = 15 }).Write(player);

        // Baseline lies at the visible roots, independently of the centered sprite and the small trunk collision.
        ForgeSceneEntity Tree(double x) => SceneBox2D.Write(
            (SceneSpritePresentation.Default with { SortOffsetY = 64 }).Write(
                ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                    new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get("GardenTree"), Enabled = true },
                    new ForgeTransform2D(x, -48, 0, 1.8, 1.8)), treeAsset)),
            new SceneBox2D(20, 12, OffsetY: 31));
        ForgeSceneEntity Pickup(ForgeSceneEntity source, double x, double y) => SceneBox2D.Write(
            (SceneSpritePresentation.Default with { SortOffsetY = 9 }).Write(
                ForgeSceneTransform2D.Write(source with { Name = EditorLocalization.Get("GardenCrystal") },
                    new ForgeTransform2D(x, y, 0, .65, .65))),
            new SceneBox2D(36, 36, IsTrigger: true, TriggerAction: 1));
        var left = Tree(-128);
        var right = Tree(128);
        var first = Pickup(crystals[0], -128, -144);
        var second = Pickup(crystals[1], 128, 102);
        var exit = SceneBox2D.Write((SceneSpritePresentation.Default with { SortOffsetY = 12 }).Write(
            ForgeSceneTransform2D.Write(beacon with { Name = EditorLocalization.Get("GardenGoal") },
                new ForgeTransform2D(258, 0, 0, .85, .85))),
            new SceneBox2D(46, 46, IsTrigger: true, TriggerAction: 3));

        // Deliberately keep trees after the robot in the authored array: movement, not storage order, determines visibility.
        scene = new SceneTileMap(64, cells).Write(SceneDepthSort.Write(SceneMovementKeys.Write(
            new SceneCamera(player.Id, .85).Write(new ScenePlayer(player.Id, 180).Write(
                scene with { Name = EditorLocalization.Get("GardenName"), Entities = [player, first, second, exit, left, right] })), "WASD"), true));
        scene = SceneHud.Write(scene, new HudDocument
        {
            Version = 1,
            Texts = [
                new HudText { Id = Guid.NewGuid(), Text = scene.Name, Anchor = HudAnchor.TopLeft,
                    OffsetX = 16, OffsetY = 10, Width = 420, Height = 44, FontSize = 24, Color = "#BEE7AC" },
                new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("GardenCount"), Anchor = HudAnchor.TopLeft,
                    OffsetX = 16, OffsetY = 58, Width = 260, Height = 40, FontSize = 20, Color = "#F5E9BA",
                    Binding = new HudBinding { Source = HudValueSource.Collected } },
                new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("GardenHint"), Anchor = HudAnchor.BottomLeft,
                    OffsetX = 16, OffsetY = 12, Width = 880, Height = 40, FontSize = 17, Color = "#E8F0DE" }
            ]
        });
        await SaveSceneAsync(project, scene);
        await CreatePrefabAsync(project, "GardenTree", left);
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"),
            "# " + scene.Name + "\n\n" + EditorLocalization.Get("GardenInstructions") + "\n");
    }

    /// <summary>Creates a four-cell original atlas: grass, flagstone, boundary hedge and a transparent overhead trellis.</summary>
    private static void WriteGardenAtlas(string directory, string path)
    {
        using var bitmap = new SKBitmap(256, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = false };
        canvas.Clear(SKColors.Transparent);
        // Rectangles stay within each tile so filtering cannot bleed between regions.
        void Rect(float x, float y, float w, float h, uint rgba)
        {
            paint.Color = new SKColor(rgba); canvas.DrawRect(x, y, w, h, paint);
        }
        Rect(0, 0, 64, 64, 0xFF355E49);
        for (int i = 0; i < 13; i++)
        {
            int x = (7 + i * 19) % 60, y = (3 + i * 27) % 60;
            Rect(x, y, 2, 4, i % 3 == 0 ? 0xFF6D9370 : 0xFF476E53);
        }
        Rect(64, 0, 64, 64, 0xFF647765);
        for (int row = 0; row < 2; row++)
        for (int col = 0; col < 2; col++)
        {
            Rect(66 + col * 32, 2 + row * 32, 28, 28, (row + col) % 2 == 0 ? 0xFF87917B : 0xFF7E8C75);
            Rect(68 + col * 32, 4 + row * 32, 24, 2, 0xFFA8B096);
        }
        Rect(128, 0, 64, 64, 0xFF254838);
        for (int i = 0; i < 4; i++)
        {
            Rect(130 + i * 16, 5, 14, 43, 0xFF426B4D);
            Rect(132 + i * 16, 7, 10, 7, 0xFF7A9C6B);
            Rect(130 + i * 16, 43, 14, 6, 0xFF36563C);
        }
        Rect(128, 50, 64, 12, 0xFF8A7659);
        Rect(128, 50, 64, 3, 0xFFB6A37B);
        Rect(192, 2, 64, 12, 0xFF55503D);
        Rect(192, 2, 64, 4, 0xFFCAB785);
        for (int i = 0; i < 5; i++)
        {
            Rect(194 + i * 12, 15, 9, 6, 0xFF456845);
            Rect(196 + i * 12, 17, 3, 3, 0xFFDBCC91);
        }
        canvas.Flush();
        SaveGardenBitmap(directory, path, bitmap);
    }

    /// <summary>Creates the tree as one transparent sprite with canopy above the authored trunk baseline.</summary>
    private static void WriteGardenTree(string directory, string path)
    {
        using var bitmap = new SKBitmap(96, 128, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Clear(SKColors.Transparent);
        void Oval(float x, float y, float w, float h, uint color)
        {
            paint.Color = new SKColor(color); canvas.DrawOval(new SKRect(x, y, x + w, y + h), paint);
        }
        Oval(21, 107, 54, 15, 0x60412724);
        paint.Color = new SKColor(0xFF503B31); canvas.DrawRoundRect(new SKRect(39, 57, 57, 118), 4, 4, paint);
        paint.Color = new SKColor(0xFF997456); canvas.DrawRoundRect(new SKRect(43, 60, 53, 114), 3, 3, paint);
        Oval(4, 24, 88, 65, 0xFF254D37);
        Oval(17, 8, 64, 61, 0xFF366344);
        Oval(8, 24, 51, 46, 0xFF5A8D57);
        Oval(40, 18, 47, 55, 0xFF4E7D4E);
        Oval(29, 13, 36, 34, 0xFF78A764);
        Oval(11, 34, 24, 16, 0xFF87B675);
        Oval(53, 49, 26, 22, 0xFF396B49);
        Oval(30, 65, 26, 16, 0xFF41734D);
        canvas.Flush();
        SaveGardenBitmap(directory, path, bitmap);
    }

    /// <summary>Writes an original generated PNG only to a new file within the staged project.</summary>
    private static void SaveGardenBitmap(string directory, string path, SKBitmap bitmap)
    {
        using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("Garden PNG encoding failed.");
        using var output = new FileStream(Path.Combine(directory, path), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        bytes.SaveTo(output);
    }
}
