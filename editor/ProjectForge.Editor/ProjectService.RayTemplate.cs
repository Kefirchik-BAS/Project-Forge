using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates a separate interactive finite-segment tutorial from the bundled robot project.</summary>
    private async Task BuildRayExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var originalRobot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var originalBeacon = scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/beacon.png");
        if (scene.Entities.Length != 4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string lineAsset = "Assets/Sprites/RayLab-Line.png", panelAsset = "Assets/Sprites/RayLab-Panel.png";
        WriteRayLine(directory, lineAsset);
        WriteContactPanel(directory, panelAsset);
        var robot = SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot with
        { Name = EditorLocalization.Get("RayLabRobot") }, new ForgeTransform2D(0, -70, 0, 1, 1)),
            new SceneBox2D(40, 44, Layer: 2, Dynamic: true, Gravity: 0, FixedRotation: true));

        ForgeSceneEntity Marker(string key, double x) =>
            ForgeSceneTransform2D.Write(originalBeacon with { Id = Guid.NewGuid(), Name = EditorLocalization.Get(key),
                Components = originalBeacon.Components.Where(c => c.TypeId != SceneBox2D.TypeId).ToArray() },
                new ForgeTransform2D(x, 0, 0, .45, .45));
        var from = Marker("RayLabFrom", -160);
        var to = Marker("RayLabTo", 160);
        var line = new SceneSpritePresentation(25, 100, 100, -1).Write(ForgeSceneSprite2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get("RayLabLine"), Enabled = true },
                new ForgeTransform2D(0, 0, 0, 5, .15)), lineAsset));
        ForgeSceneEntity Wall(double x, double y, double sx, double sy) =>
            SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get("RayLabWall"), Enabled = true },
                new ForgeTransform2D(x, y, 0, sx, sy)), panelAsset), new SceneBox2D(64, 64));
        scene = new ScenePlayer(robot.Id, 180).Write(SceneCamera.Default.Write(scene with
        {
            Name = EditorLocalization.Get("RayLabName"),
            Entities = [Wall(0,-135,6.5,.25), Wall(0,135,6.5,.25), Wall(-208,0,.25,4.0), Wall(208,0,.25,4.0),
                from, to, line, robot]
        }));
        var draft = SceneGraphDraft.Create(scene.Name, [], sceneEntities: GraphEntities(scene));
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var hit = draft.AddVariable(EditorLocalization.Get("RayLabState").TrimEnd(' ', ':'), 0);
        var ray = draft.AddNode(GraphNodeTypes.BranchRay2D, 276, 250);
        draft.SetProperties(ray, "", from.Id, 1, visible: false, secondaryValue: 2, otherEntity: to.Id);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 40, 250);
        draft.SetProperties(timer, "", null, 3, repeat: true);
        draft.Disconnect(start, "out");
        draft.Connect(start, "out", ray); draft.Connect(timer, "out", ray);
        void Branch(string port, Guid message, int value, int opacity, string text, double y)
        {
            var set = draft.AddNode(GraphNodeTypes.SetInt, 500, y);
            draft.SetProperties(set, "", hit, value);
            var light = draft.AddNode(GraphNodeTypes.SetOpacity, 730, y);
            draft.SetProperties(light, "", line.Id, opacity);
            draft.Move(message, 960, y);
            draft.SetProperties(message, EditorLocalization.Get(text), null, 0);
            draft.Connect(ray, port, set); draft.Connect(set, "out", light); draft.Connect(light, "out", message);
            draft.Connect(message, "out", end);
        }
        Branch("true", yes, 1, 100, "RayLabHit", 80);
        Branch("false", draft.AddNode(GraphNodeTypes.Message, 960, 440), 0, 25, "RayLabMiss", 440);
        draft.Move(end, 1190, 250);
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Texts =
        [
            new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("RayLabState"), Anchor = HudAnchor.TopLeft,
                OffsetX = 16, OffsetY = 16, Width = 400, Height = 40, FontSize = 23, Color = "#85F4DB",
                Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = hit } },
            new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("RayLabHint"), Anchor = HudAnchor.BottomLeft,
                OffsetX = 16, OffsetY = 12, Width = 720, Height = 46, FontSize = 18, Color = "#F2F6FB" }
        ] });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"), "# " + scene.Name + "\n\n" + EditorLocalization.Get("RayLabInstructions") + "\n");
    }

    /// <summary>Writes an original transparent dashed marker; the sprite itself has no collider.</summary>
    private static void WriteRayLine(string directory, string asset)
    {
        using var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = false, Color = new SKColor(81, 239, 209) };
        canvas.Clear(SKColors.Transparent);
        for (int x = 0; x < 64; x += 8) canvas.DrawRect(x, 4, 5, 56, paint);
        canvas.Flush();
        using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("Could not encode segment marker.");
        using var file = new FileStream(Path.Combine(directory, asset), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        bytes.SaveTo(file);
    }
}
