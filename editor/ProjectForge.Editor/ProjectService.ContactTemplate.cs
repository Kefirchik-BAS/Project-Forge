using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates an isolated editable contact lab from the staged robot template.</summary>
    private async Task BuildContactExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var originalRobot = scene.Entities.Single(entity => entity.Id == ScenePlayer.Read(scene).Id);
        var beacon = scene.Entities.Single(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == "Assets/Sprites/beacon.png");
        if (scene.Entities.Length != 4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tilePath = "Assets/Sprites/ContactLab-Panel.png";
        WriteContactPanel(directory, tilePath);
        const string sensorPath = "Assets/Sprites/ContactLab-Sensor.png";
        WriteContactSensor(directory, sensorPath);
        var robot = SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot with
        { Name = EditorLocalization.Get("ContactLabRobot") }, new ForgeTransform2D(0, -70, 0, 1, 1)),
            new SceneBox2D(40, 44, Dynamic: true, Density: 1, FixedRotation: true, Platformer: true, JumpSpeed: 6.5));
        // A square panel, scaled to the exact same extents as the 64x64 local solid shape.
        ForgeSceneEntity Panel(string key, double x, double y, double sx, double sy) =>
            SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            { Id = Guid.NewGuid(), Name = EditorLocalization.Get(key), Enabled = true },
            new ForgeTransform2D(x, y, 0, sx, sy)), tilePath), new SceneBox2D(64, 64));
        var ground = Panel("ContactLabGround", 0, 126, 8, .375);
        var left = Panel("ContactLabWall", -268, 0, .375, 4);
        var right = Panel("ContactLabWall", 268, 0, .375, 4);
        // The narrow cyan zone is a native sensor, not a blocking platform. Walking sideways out
        // of it changes the sensor counter without changing the solid ground-contact counter.
        var sensor = new SceneSpritePresentation(35, 100, 100, -1).Write(
            SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                { Id = Guid.NewGuid(), Name = EditorLocalization.Get("ContactLabSensor"), Enabled = true },
                new ForgeTransform2D(0, 92, 0, 2.5, .375)), sensorPath), new SceneBox2D(64, 64, IsTrigger: true)));
        var indicator = new SceneSpritePresentation(25, 100, 100).Write(ForgeSceneTransform2D.Write(beacon with
        {
            Name = EditorLocalization.Get("ContactLabIndicator"),
            Components = beacon.Components.Where(component => component.TypeId != SceneBox2D.TypeId).ToArray()
        }, new ForgeTransform2D(-195, -85, 0, 1, 1)));
        scene = new ScenePlayer(robot.Id, 180).Write(SceneCamera.Default.Write(scene with
        { Name = EditorLocalization.Get("ContactLabName"), Entities = [ground, left, right, sensor, indicator, robot] }));

        // Both directions are editable, and callbacks mutate only local counters and presentation.
        var draft = SceneGraphDraft.Create(scene.Name, GraphTriggers(scene), sceneEntities: GraphEntities(scene),
            dynamicBodies: GraphDynamicBodies(scene), solidBodies: GraphSolidBodies(scene));
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        draft.SetProperties(message, EditorLocalization.Get("ContactLabHint"), null, 0);
        var begins = draft.AddVariable(EditorLocalization.Get("ContactLabEnter").TrimEnd(' ', ':'), 0);
        var ends = draft.AddVariable(EditorLocalization.Get("ContactLabExit").TrimEnd(' ', ':'), 0);
        void AddEdge(string type, Guid variable, int opacity, string text, double y)
        {
            var edge = draft.AddNode(type, 40, y);
            draft.SetProperties(edge, "", robot.Id, 0, otherEntity: ground.Id);
            var count = draft.AddNode(GraphNodeTypes.AddInt, 270, y);
            draft.SetProperties(count, "", variable, 1);
            var light = draft.AddNode(GraphNodeTypes.SetOpacity, 500, y);
            draft.SetProperties(light, "", indicator.Id, opacity);
            var status = draft.AddNode(GraphNodeTypes.Message, 730, y);
            draft.SetProperties(status, EditorLocalization.Get(text), null, 0);
            var end = draft.AddNode(GraphNodeTypes.End, 960, y);
            draft.Connect(edge, "out", count); draft.Connect(count, "out", light);
            draft.Connect(light, "out", status); draft.Connect(status, "out", end);
        }
        AddEdge(GraphNodeTypes.ContactEnter, begins, 100, "ContactLabOn", 250);
        AddEdge(GraphNodeTypes.ContactExit, ends, 25, "ContactLabOff", 450);
        var sensorBegins = draft.AddVariable(EditorLocalization.Get("ContactLabSensorEnter").TrimEnd(' ', ':'), 0);
        var sensorEnds = draft.AddVariable(EditorLocalization.Get("ContactLabSensorExit").TrimEnd(' ', ':'), 0);
        void AddSensorEdge(string type, Guid variable, int opacity, double y)
        {
            var edge = draft.AddNode(type, 40, y);
            draft.SetProperties(edge, "", sensor.Id, 0, otherEntity: robot.Id);
            var count = draft.AddNode(GraphNodeTypes.AddInt, 270, y);
            draft.SetProperties(count, "", variable, 1);
            var light = draft.AddNode(GraphNodeTypes.SetOpacity, 500, y);
            draft.SetProperties(light, "", sensor.Id, opacity);
            var end = draft.AddNode(GraphNodeTypes.End, 730, y);
            draft.Connect(edge, "out", count); draft.Connect(count, "out", light); draft.Connect(light, "out", end);
        }
        AddSensorEdge(GraphNodeTypes.SensorEnter, sensorBegins, 100, 650);
        AddSensorEdge(GraphNodeTypes.SensorExit, sensorEnds, 35, 850);

        HudText Counter(string key, Guid variable, int y, string color) => new()
        {
            Id = Guid.NewGuid(), Text = EditorLocalization.Get(key), Anchor = HudAnchor.TopLeft,
            OffsetX = 16, OffsetY = y, Width = 340, Height = 36, FontSize = 21, Color = color,
            Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = variable }
        };
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Texts =
        [
            Counter("ContactLabEnter", begins, 16, "#87E9D1"),
            Counter("ContactLabExit", ends, 48, "#F3C583"),
            Counter("ContactLabSensorEnter", sensorBegins, 80, "#79D8FF"),
            Counter("ContactLabSensorExit", sensorEnds, 112, "#C2A0FF"),
            new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("ContactLabHint"), Anchor = HudAnchor.BottomLeft,
                OffsetX = 16, OffsetY = 12, Width = 780, Height = 46, FontSize = 18, Color = "#F2F6FB" }
        ] });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"), "# " + scene.Name + "\n\n" +
            EditorLocalization.Get("ContactLabInstructions") + "\n");
    }

    /// <summary>Writes an original transparent sensor marker, without changing bundled source assets.</summary>
    private static void WriteContactSensor(string directory, string asset)
    {
        using var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = false };
        canvas.Clear(SKColors.Transparent);
        paint.Color = new SKColor(26, 163, 215, 54); canvas.DrawRect(0, 0, 64, 64, paint);
        paint.Color = new SKColor(91, 220, 247, 220);
        canvas.DrawRect(0, 0, 64, 4, paint); canvas.DrawRect(0, 60, 64, 4, paint);
        canvas.DrawRect(0, 0, 2, 64, paint); canvas.DrawRect(62, 0, 2, 64, paint);
        for (int x = 8; x < 60; x += 8) { canvas.DrawRect(x, 8, 2, 5, paint); canvas.DrawRect(x, 51, 2, 5, paint); }
        canvas.Flush();
        using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("Could not encode sensor marker.");
        using var file = new FileStream(Path.Combine(directory, asset), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        bytes.SaveTo(file);
    }

    /// <summary>Writes one original geometric lab panel, never overwriting a source asset.</summary>
    private static void WriteContactPanel(string directory, string asset)
    {
        using var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = false };
        canvas.Clear(new SKColor(26, 43, 61));
        paint.Color = new SKColor(62, 90, 106); canvas.DrawRect(0, 0, 64, 8, paint);
        paint.Color = new SKColor(99, 197, 181); canvas.DrawRect(0, 2, 64, 4, paint);
        paint.Color = new SKColor(52, 73, 92); canvas.DrawRect(4, 17, 56, 38, paint);
        paint.Color = new SKColor(19, 33, 48); canvas.DrawRect(0, 56, 64, 8, paint);
        canvas.Flush();
        using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("Could not encode contact panel.");
        using var file = new FileStream(Path.Combine(directory, asset), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        bytes.SaveTo(file);
    }
}
