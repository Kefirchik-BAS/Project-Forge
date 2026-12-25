using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates a separate interactive oriented-area tutorial from the bundled robot project.</summary>
    private async Task BuildAreaExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var originalRobot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        if (scene.Entities.Length != 4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string areaAsset = "Assets/Sprites/AreaLab-Region.png", panelAsset = "Assets/Sprites/AreaLab-Panel.png";
        WriteAreaMarker(directory, areaAsset);
        WriteContactPanel(directory, panelAsset);
        var robot = SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot with
        { Name = EditorLocalization.Get("AreaLabRobot") }, new ForgeTransform2D(0, -96, 0, 1, 1)),
            new SceneBox2D(40, 44, Layer: 2, Dynamic: true, Gravity: 0, FixedRotation: true));

        // A 64 px square sprite scaled to 160×56 world units and rotated by 30° matches the query.
        var region = new SceneSpritePresentation(25, 100, 100, -1).Write(ForgeSceneSprite2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get("AreaLabRegion"), Enabled = true },
                new ForgeTransform2D(0, 0, 30, 2.5, .875)), areaAsset));
        ForgeSceneEntity Wall(double x, double y, double sx, double sy) =>
            SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get("AreaLabWall"), Enabled = true },
                new ForgeTransform2D(x, y, 0, sx, sy)), panelAsset), new SceneBox2D(64, 64));
        scene = new ScenePlayer(robot.Id, 180).Write(SceneCamera.Default.Write(scene with
        {
            Name = EditorLocalization.Get("AreaLabName"),
            Entities = [Wall(0,-150,6.5,.25), Wall(0,150,6.5,.25), Wall(-208,0,.25,4.5), Wall(208,0,.25,4.5),
                region, robot]
        }));
        var draft = SceneGraphDraft.Create(scene.Name, [], sceneEntities: GraphEntities(scene));
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var hit = draft.AddVariable(EditorLocalization.Get("AreaLabState").TrimEnd(' ', ':'), 0);
        var area = draft.AddNode(GraphNodeTypes.BranchArea2D, 276, 250);
        draft.SetProperties(area, "", region.Id, 1, visible: false, secondaryValue: 2, areaHalfWidth: 80, areaHalfHeight: 28);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 40, 250);
        draft.SetProperties(timer, "", null, 3, repeat: true);
        draft.Disconnect(start, "out");
        draft.Connect(start, "out", area); draft.Connect(timer, "out", area);
        void Branch(string port, Guid message, int value, int opacity, string text, double y)
        {
            var set = draft.AddNode(GraphNodeTypes.SetInt, 500, y);
            draft.SetProperties(set, "", hit, value);
            var light = draft.AddNode(GraphNodeTypes.SetOpacity, 730, y);
            draft.SetProperties(light, "", region.Id, opacity);
            draft.Move(message, 960, y);
            draft.SetProperties(message, EditorLocalization.Get(text), null, 0);
            draft.Connect(area, port, set); draft.Connect(set, "out", light); draft.Connect(light, "out", message);
            draft.Connect(message, "out", end);
        }
        Branch("true", yes, 1, 100, "AreaLabHit", 80);
        Branch("false", draft.AddNode(GraphNodeTypes.Message, 960, 440), 0, 25, "AreaLabMiss", 440);
        draft.Move(end, 1190, 250);
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Texts =
        [
            new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("AreaLabState"), Anchor = HudAnchor.TopLeft,
                OffsetX = 16, OffsetY = 16, Width = 400, Height = 40, FontSize = 23, Color = "#85F4DB",
                Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = hit } },
            new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("AreaLabHint"), Anchor = HudAnchor.BottomLeft,
                OffsetX = 16, OffsetY = 12, Width = 720, Height = 46, FontSize = 18, Color = "#F2F6FB" }
        ] });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"), "# " + scene.Name + "\n\n" + EditorLocalization.Get("AreaLabInstructions") + "\n");
    }

    /// <summary>Writes a translucent rectangular boundary with visible corners; the sprite itself has no collider.</summary>
    private static void WriteAreaMarker(string directory, string asset)
    {
        using var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = false, Color = new SKColor(66, 232, 210, 48) };
        canvas.Clear(SKColors.Transparent);
        canvas.DrawRect(0, 0, 64, 64, paint);
        paint.Color = new SKColor(81, 239, 209);
        // Dashed edges and stronger corner markers make the true query footprint readable.
        for (int i = 0; i < 64; i += 8)
        {
            canvas.DrawRect(i, 0, 5, 2, paint);
            canvas.DrawRect(i, 62, 5, 2, paint);
            canvas.DrawRect(0, i, 2, 5, paint);
            canvas.DrawRect(62, i, 2, 5, paint);
        }
        foreach (int x in new[] { 0, 58 })
            foreach (int y in new[] { 0, 58 })
                canvas.DrawRect(x, y, 6, 6, paint);
        canvas.Flush();
        using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("Could not encode area marker.");
        using var file = new FileStream(Path.Combine(directory, asset), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        bytes.SaveTo(file);
    }
}
