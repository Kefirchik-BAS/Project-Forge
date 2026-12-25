using ProjectForge.VisualLogic;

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
        var camera = new SceneCamera(player.Id, 1, new CameraProfile(36, 0, 64, 36, 0.12, true, -850, -340, 850, 340));
        scene = camera.Write(scene with
        {
            Name = EditorLocalization.Get("TourName"),
            Entities = [goal, near, far, player]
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
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
    }

    /// <summary>Keep sprite and animation assets, replacing only the transform, display name and collider.</summary>
    private static ForgeSceneEntity PlaceCameraActor(ForgeSceneEntity source, string key, int x, SceneBox2D shape)
    {
        var actor = source with { Name = EditorLocalization.Get(key) };
        return SceneBox2D.Write(ForgeSceneTransform2D.Write(actor, ForgeTransform2D.Default with { PositionX = x, PositionY = -shape.OffsetY }), shape);
    }
}
