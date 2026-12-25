using ProjectForge.VisualLogic;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Turn a private, staged copy of the bundled robot demo into an editable camera tutorial.</summary>
    private async Task BuildCameraExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var robot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var beacon = scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/beacon.png");
        var crystals = scene.Entities.Where(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/crystal.png").ToArray();
        if (scene.Entities.Length != 4 || crystals.Length != 2)
            throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));

        // The two reusable sensors stay visible, so moving back through either zone works too.
        var near = PlaceCameraActor(crystals[0], "TourZoom", -130, new SceneBox2D(110, 150, OffsetY: 72, IsTrigger: true));
        var far = PlaceCameraActor(crystals[1], "TourLook", 120, new SceneBox2D(110, 150, OffsetY: 72, IsTrigger: true));
        var goal = PlaceCameraActor(beacon, "TourFinish", 345, new SceneBox2D(56, 90, IsTrigger: true, TriggerAction: 3));
        var player = PlaceCameraActor(robot, "TourPlayer", -345, new SceneBox2D(40, 44));
        // Two independent landscape props demonstrate slower camera travel and a graph-driven fade.
        const string ridgePath = "Assets/Sprites/Tour-Ridge.png", mistPath = "Assets/Sprites/Tour-Mist.png";
        var projectDirectory = Path.GetDirectoryName(project.ProjectFilePath)!;
        WriteTourLandscape(projectDirectory, ridgePath, distant: true);
        WriteTourLandscape(projectDirectory, mistPath, distant: false);
        var ridge = CameraLandscape(ridgePath, "TourRidge", -160, -100, 4, new(70, 25, 45, -20));
        var mist = CameraLandscape(mistPath, "TourMist", -290, 40, 4, new(0, 55, 75, -10));
        var camera = new SceneCamera(player.Id, 1, new CameraProfile(36, 0, 64, 36, 0.12, true, -850, -340, 850, 340));
        scene = camera.Write(scene with
        {
            Name = EditorLocalization.Get("TourName"),
            Entities = [ridge, mist, goal, near, far, player]
        });
        await SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create(scene.Name, GraphTriggers(scene), sceneEntities: GraphEntities(scene));
        var hint = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message);
        draft.SetProperties(hint.Id, EditorLocalization.Get("TourHint"), null, 0);
        draft.AddCameraZone(near.Id);

        // Widen the view before focusing on the finish, keeping the approaching robot on screen.
        var wide = draft.AddCameraZone(far.Id);
        draft.SetProperties(wide, "", null, 65);
        var end = draft.Document.Connections.Single(c => c.FromNodeId == wide).ToNodeId;
        var pos = draft.Find(end)!.Position;
        draft.Move(end, pos.X + 260, pos.Y);
        var focus = draft.AddNode(GraphNodeTypes.FollowCamera, pos.X, pos.Y);
        draft.SetProperties(focus, "", goal.Id, 0);
        draft.Connect(wide, "out", focus);
        draft.Connect(focus, "out", end);

        // A visible timer-driven fade: every tenth of a second add 10%, limited to the visual range.
        var alpha = draft.AddVariable(EditorLocalization.Get("TourMistAlpha"), 0);
        double fadeRow = draft.Document.Nodes.Max(node => node.Position.Y) + 180;
        var timer = draft.AddNode(GraphNodeTypes.Timer, 40, fadeRow);
        draft.SetProperties(timer, "", null, 6, repeat: true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 295, fadeRow);
        draft.SetProperties(add, "", alpha, 10);
        var fade = draft.AddNode(GraphNodeTypes.SetOpacity, 550, fadeRow);
        draft.SetProperties(fade, "", mist.Id, 0, operandVariable: alpha);
        var limit = draft.AddNode(GraphNodeTypes.BranchIntGe, 805, fadeRow);
        draft.SetProperties(limit, "", alpha, 100);
        var cap = draft.AddNode(GraphNodeTypes.SetInt, 1060, fadeRow + 180);
        draft.SetProperties(cap, "", alpha, 100);
        var done = draft.AddNode(GraphNodeTypes.End, 1315, fadeRow);
        draft.Connect(timer, "out", add);
        draft.Connect(add, "out", fade);
        draft.Connect(fade, "out", limit);
        draft.Connect(limit, "true", cap);
        draft.Connect(limit, "false", done);
        draft.Connect(cap, "out", done);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
    }

    /// <summary>Creates a decorative, non-colliding sprite with its own immutable authored appearance.</summary>
    private static ForgeSceneEntity CameraLandscape(string asset, string key, int x, int y, double scale, SceneSpritePresentation appearance) =>
        appearance.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get(key), Enabled = true },
            new ForgeTransform2D(x, y, 0, scale, scale)), asset));

    /// <summary>Writes a small original geometric landscape PNG only inside the new staged template.</summary>
    private static void WriteTourLandscape(string directory, string asset, bool distant)
    {
        using var bitmap = new SKBitmap(256, 128, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { IsAntialias = true };
        if (distant)
        {
            paint.Color = new SKColor(216, 226, 205, 255);
            canvas.DrawCircle(186, 27, 21, paint);
            paint.Color = new SKColor(43, 75, 96, 235);
            using var mountain = new SKPath();
            mountain.MoveTo(0, 108); mountain.LineTo(48, 47); mountain.LineTo(77, 78);
            mountain.LineTo(119, 26); mountain.LineTo(175, 91); mountain.LineTo(211, 52);
            mountain.LineTo(256, 114); mountain.LineTo(256, 128); mountain.LineTo(0, 128); mountain.Close();
            canvas.DrawPath(mountain, paint);
            paint.Color = new SKColor(167, 193, 205, 255);
            using var snow = new SKPath();
            snow.MoveTo(98, 53); snow.LineTo(119, 26); snow.LineTo(145, 57);
            snow.LineTo(125, 45); snow.LineTo(116, 55); snow.LineTo(108, 48); snow.Close();
            canvas.DrawPath(snow, paint);
        }
        else
        {
            paint.Color = new SKColor(76, 148, 157, 145);
            canvas.DrawOval(new SKRect(4, 43, 186, 68), paint);
            canvas.DrawOval(new SKRect(63, 54, 251, 81), paint);
            paint.Color = new SKColor(133, 192, 189, 120);
            canvas.DrawOval(new SKRect(12, 72, 222, 91), paint);
            canvas.DrawOval(new SKRect(95, 92, 250, 105), paint);
        }
        canvas.Flush();
        using var bytes = bitmap.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidDataException("Could not encode camera landscape.");
        using var file = new FileStream(Path.Combine(directory, asset), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        bytes.SaveTo(file);
    }

    /// <summary>Keep sprite and animation assets, replacing only the transform, display name and collider.</summary>
    private static ForgeSceneEntity PlaceCameraActor(ForgeSceneEntity source, string key, int x, SceneBox2D shape)
    {
        var actor = source with { Name = EditorLocalization.Get(key) };
        return SceneBox2D.Write(ForgeSceneTransform2D.Write(actor, ForgeTransform2D.Default with { PositionX = x, PositionY = -shape.OffsetY }), shape);
    }
}
