using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates a self-contained Box2D lab with equal starting velocities and different damping.</summary>
    private async Task BuildMotionExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var originalRobot = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        if (scene.Entities.Length != 4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = "Assets/Sprites/MotionLab-Panel.png";
        WriteContactPanel(directory, asset);

        // Separate lanes and reciprocal masks keep the comparison reproducible even while moving the robot.
        var robot = SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot,
            new ForgeTransform2D(0, 144, 0, 1, 1)),
            new SceneBox2D(40, 44, Layer: 2, CollidesWith: 1, Dynamic: true, Gravity: 0, FixedRotation: true));
        ForgeSceneEntity Panel(string name, double x, double y, double sx, double sy, SceneBox2D box) =>
            SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                new ForgeSceneEntity { Id = Guid.NewGuid(), Name = EditorLocalization.Get(name), Enabled = true },
                new ForgeTransform2D(x, y, 0, sx, sy)), asset), box);
        ForgeSceneEntity Wall(double x, double y, double sx, double sy) =>
            Panel("AreaLabWall",x,y,sx,sy,new SceneBox2D(64,64));
        var motion = new SceneBox2D(64,64,Layer:3,CollidesWith:1,Dynamic:true,Gravity:0,
            InitialVelocityX:80,InitialAngularVelocity:60);
        var free = Panel("MotionLabFree",-180,-104,.65,.65,motion);
        var damped = Panel("MotionLabDamped",-180,36,.65,.65,motion with { LinearDamping=3,AngularDamping=3 });
        scene = new ScenePlayer(robot.Id,180).Write(SceneCamera.Default.Write(scene with
        {
            Name = EditorLocalization.Get("MotionLabName"),
            Entities = [Wall(0,-210,8,.25),Wall(0,210,8,.25),Wall(-256,0,.25,6.5),
                Wall(256,0,.25,6.5),free,damped,robot]
        }));
        HudText Text(string key,int y,string color) => new()
        {
            Id=Guid.NewGuid(),Text=EditorLocalization.Get(key),Anchor=HudAnchor.TopLeft,
            OffsetX=16,OffsetY=y,Width=740,Height=34,FontSize=18,Color=color
        };
        scene = SceneHud.Write(scene,new HudDocument { Version=1, Texts=[
            Text("MotionLabFreeHint",12,"#87E9D1"),Text("MotionLabDampedHint",44,"#F3C583"),
            new HudText { Id=Guid.NewGuid(),Text=EditorLocalization.Get("MotionLabHint"),Anchor=HudAnchor.BottomLeft,
                OffsetX=16,OffsetY=12,Width=880,Height=46,FontSize=18,Color="#F2F6FB" }
        ]});
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:GraphEntities(scene),dynamicBodies:GraphDynamicBodies(scene),angularBodies:GraphAngularBodies(scene));
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        draft.SetProperties(message,EditorLocalization.Get("MotionLabName"),null,0);
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        // Apply the same vector to both bodies: damping, not a scripted approximation, changes the result.
        void AddPair(string key,string type,int x,int y,int row,string status)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,row);
            draft.SetProperties(entry,key,null,0);
            var first=draft.AddNode(type,260,row);
            draft.SetProperties(first,"",free.Id,x,secondaryValue:y);
            var second=draft.AddNode(type,480,row);
            draft.SetProperties(second,"",damped.Id,x,secondaryValue:y);
            var info=draft.AddNode(GraphNodeTypes.Message,700,row);
            draft.SetProperties(info,EditorLocalization.Get(status),null,0);
            draft.Connect(entry,"out",first); draft.Connect(first,"out",second);
            draft.Connect(second,"out",info); draft.Connect(info,"out",end);
        }
        AddPair("R",GraphNodeTypes.SetVelocity2D,16,0,230,"MotionLabRelaunched");
        AddPair("X",GraphNodeTypes.SetVelocity2D,0,0,410,"MotionLabStopped");
        AddPair("I",GraphNodeTypes.ApplyImpulse2D,5,0,590,"MotionLabImpulse");
        AddPair("T",GraphNodeTypes.SetAngularVelocity2D,20,0,1100,"MotionLabSpin");
        AddPair("G",GraphNodeTypes.SetAngularVelocity2D,0,0,1280,"MotionLabSpinStop");
        AddPair("H",GraphNodeTypes.ApplyAngularImpulse2D,10,0,1460,"MotionLabSpinImpulse");
        // A live speed query drives appearance without modifying physics.
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,770);
        draft.SetProperties(timer,"",null,10,repeat:true);
        var condition=draft.AddNode(GraphNodeTypes.BranchBodySpeed2D,260,770);
        draft.SetProperties(condition,"",damped.Id,5);
        var bright=draft.AddNode(GraphNodeTypes.SetOpacity,480,750);
        var dim=draft.AddNode(GraphNodeTypes.SetOpacity,480,900);
        draft.SetProperties(bright,"",damped.Id,100);
        draft.SetProperties(dim,"",damped.Id,35);
        draft.Connect(timer,"out",condition);
        draft.Connect(condition,"true",bright); draft.Connect(condition,"false",dim);
        draft.Connect(bright,"out",end); draft.Connect(dim,"out",end);
        draft.Move(end,940,50);
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(directory,"README.md"), "# "+scene.Name+"\n\n"+EditorLocalization.Get("MotionLabInstructions")+"\n");
    }
}
