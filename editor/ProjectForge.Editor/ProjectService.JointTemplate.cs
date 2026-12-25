using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds an independent editable lab with two real Box2D joints and a controllable robot.</summary>
    private async Task BuildJointExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var originalRobot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        if (scene.Entities.Length != 4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = "Assets/Sprites/JointLab-Panel.png";
        WriteContactPanel(directory, asset);
        var robot = SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot,
            new ForgeTransform2D(0, 144, 0, 1, 1)), new SceneBox2D(40, 44, Dynamic: true, Gravity: 0, FixedRotation: true));

        ForgeSceneEntity Panel(string name, double x, double y, double sx, double sy, bool dynamic = false) =>
            SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get(name), Enabled = true },
                new ForgeTransform2D(x, y, 0, sx, sy)), asset), new SceneBox2D(64, 64, Dynamic: dynamic));
        var left = Panel("JointLabSupport", -120, -110, .5, .5);
        var right = Panel("JointLabSupport", 120, -110, .5, .5);
        // Initial offset gives a visible pendulum swing and spring relaxation without user input.
        var rigid = SceneDistanceJoint2D.Write(Panel("JointLabRigid", -185, -10, .65, .65, true),
            new SceneDistanceJoint2D(left.Id, Length: Math.Sqrt(65*65 + 100*100)));
        var spring = SceneDistanceJoint2D.Write(Panel("JointLabSpring", 162, 34, .65, .65, true),
            new SceneDistanceJoint2D(right.Id, Length: 100, Spring: true, Hertz: 2, Damping: .15));
        scene = new ScenePlayer(robot.Id, 180).Write(SceneCamera.Default.Write(scene with
        {
            Name = EditorLocalization.Get("JointLabName"),
            Entities = [Panel("AreaLabWall",0,-210,8,.25), Panel("AreaLabWall",0,210,8,.25),
                Panel("AreaLabWall",-256,0,.25,6.5), Panel("AreaLabWall",256,0,.25,6.5), left, right, rigid, spring, robot]
        }));
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Texts =
        [
            new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("JointLabHint"), Anchor = HudAnchor.BottomLeft,
                OffsetX = 16, OffsetY = 12, Width = 720, Height = 46, FontSize = 18, Color = "#F2F6FB" }
        ] });
        var draft = SceneGraphDraft.Create(scene.Name, [], sceneEntities: GraphEntities(scene),
            dynamicBodies: GraphDynamicBodies(scene), solidBodies: GraphSolidBodies(scene));
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        draft.SetProperties(message, EditorLocalization.Get("JointLabName"), null, 0);
        var end = draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        // The lab exposes both authored and temporary runtime constraints without touching saved assets.
        var breakKey = draft.AddNode(GraphNodeTypes.KeyDown,40,230);
        draft.SetProperties(breakKey,"B",null,0);
        var breakNode = draft.AddNode(GraphNodeTypes.BreakJoint2D,276,230);
        draft.SetProperties(breakNode,"",spring.Id,0);
        var brokenMessage = draft.AddNode(GraphNodeTypes.Message,512,230);
        draft.SetProperties(brokenMessage,EditorLocalization.Get("JointLabBroken"),null,0);
        draft.Connect(breakKey,"out",breakNode); draft.Connect(breakNode,"out",brokenMessage); draft.Connect(brokenMessage,"out",end);
        var restoreKey = draft.AddNode(GraphNodeTypes.KeyDown,40,410);
        draft.SetProperties(restoreKey,"R",null,0);
        var restoreNode = draft.AddNode(GraphNodeTypes.CreateJoint2D,276,410);
        draft.SetProperties(restoreNode,"",spring.Id,100,visible:true,otherEntity:right.Id,jointHertzTenths:20,jointDampingPercent:15);
        var restoredMessage = draft.AddNode(GraphNodeTypes.Message,512,410);
        draft.SetProperties(restoredMessage,EditorLocalization.Get("JointLabRestored"),null,0);
        draft.Connect(restoreKey,"out",restoreNode); draft.Connect(restoreNode,"out",restoredMessage); draft.Connect(restoredMessage,"out",end);
        draft.Move(end,760,50);
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"), "# " + scene.Name + "\n\n" + EditorLocalization.Get("JointLabInstructions") + "\n");
    }
}
