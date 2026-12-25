using System.Globalization;
using System.Numerics;
using System.Text;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Build a reproducible drop, stack, roll and bounce laboratory, including the original local sphere.</summary>
    private static async Task<ForgeSceneManifest> Build3DPhysicsLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        const string asset=ProjectMeshAssets.Prefix+"LaboratorySphere.obj";
        await File.WriteAllTextAsync(Path.Combine(stage,asset),BuildLaboratorySphere());
        ScenePrimitive3D Box(string label,Vector3 position,Vector3 size,Vector3 rotation,int colour,bool dynamic=false) =>
            new(Guid.NewGuid(),EditorLocalization.Get(label),true,"cube",position,rotation,size,colour,
                Body:new SceneBody3D(dynamic?"dynamic":"static","box",size/2,.5f,Vector3.Zero,700,.65f,.05f,1));
        ScenePrimitive3D Ball(string label,Vector3 position,float radius,int colour,float restitution,Vector3 velocity=default) =>
            new(Guid.NewGuid(),EditorLocalization.Get(label),true,"obj",position,Vector3.Zero,new(radius),colour,asset,
                Body:new SceneBody3D("dynamic","sphere",new(radius),radius,velocity,550,.5f,restitution,1));
        var items=new []
        {
            Box("Physics3DLabFloor",new(0,-.4f,0),new(12,.8f,10),Vector3.Zero,0x35495E),
            Box("Physics3DLabWall",new(-5.8f,.55f,0),new(.4f,1.1f,10),Vector3.Zero,0x637A91),
            Box("Physics3DLabWall",new(5.8f,.55f,0),new(.4f,1.1f,10),Vector3.Zero,0x637A91),
            Box("Physics3DLabWall",new(0,.55f,-4.8f),new(11.2f,1.1f,.4f),Vector3.Zero,0x637A91),
            Box("Physics3DLabWall",new(0,.3f,4.8f),new(11.2f,.6f,.4f),Vector3.Zero,0x637A91),
            Box("Physics3DLabRamp",new(-2,1.2f,-1.7f),new(3.4f,.35f,2),new(0,0,-28),0x89755F),
            Ball("Physics3DLabBall",new(-3.2f,3.8f,-1.7f),.48f,0x61D9D0,.25f),
            Box("Physics3DLabBox",new(-2,.55f,2.1f),new(1.05f),Vector3.Zero,0xE2B46A,true),
            Box("Physics3DLabBox",new(-1.88f,2.1f,2.1f),new(.95f),new(0,12,6),0xE69A52,true),
            Box("Physics3DLabBox",new(-1.82f,4.1f,2.1f),new(.85f),new(0,-18,8),0xD67652,true),
            Ball("Physics3DLabSoftBall",new(2.2f,3.6f,-.2f),.55f,0xB9AFE5,.05f),
            Ball("Physics3DLabBouncyBall",new(4.05f,3.6f,-.2f),.55f,0xF5CC65,.8f)
        };
        scene=ScenePrimitives3D.Write(scene with {Name=EditorLocalization.Get("Physics3DLabTitle")},items);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(10,9,13),new(0,1.1f,0),50,.1f,80));
        // The cyan sphere demonstrates all four graph commands, independently of other physics bodies.
        var controlled=items.Single(p=>p.Name==EditorLocalization.Get("Physics3DLabBall"));
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:GraphObjects3D(scene),dynamicBodies3D:GraphDynamicBodies3D(scene));
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        draft.Connect(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id,"out",end);
        void Motion(string key,string type,int x,int y,int z,double row)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,row);
            draft.SetProperties(entry,key,null,0);
            var action=draft.AddNode(type,300,row);
            draft.SetProperties(action,"",controlled.Id,x,secondaryValue:y,tertiaryValue:z);
            draft.Connect(entry,"out",action);draft.Connect(action,"out",end);
        }
        Motion("R",GraphNodeTypes.SetVelocity3D,30,0,0,210);
        Motion("X",GraphNodeTypes.SetVelocity3D,0,0,0,370);
        Motion("T",GraphNodeTypes.SetAngularVelocity3D,0,50,0,530);
        Motion("G",GraphNodeTypes.SetAngularVelocity3D,0,0,0,690);
        Motion("I",GraphNodeTypes.ApplyImpulse3D,3000,0,0,850);
        Motion("H",GraphNodeTypes.ApplyAngularImpulse3D,0,500,0,1010);
        // A separate periodic event reads the native magnitudes before any deferred commands.
        var linear=draft.AddVariable(EditorLocalization.Get("Physics3DLabLinearState"),0);
        var angular=draft.AddVariable(EditorLocalization.Get("Physics3DLabAngularState"),0);
        var linearValue=draft.AddVariable(EditorLocalization.Get("Physics3DLabLinearValue"),0);
        var angularValue=draft.AddVariable(EditorLocalization.Get("Physics3DLabAngularValue"),0);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,1200);draft.SetProperties(timer,"",null,6);
        Guid Condition(string type,Guid variable,Guid next,double x,double row)
        {
            var condition=draft.AddNode(type,x,row);draft.SetProperties(condition,"",controlled.Id,10);
            foreach(var (port,value,y) in new[]{("true",1,row-60),("false",0,row+60)})
            {
                var set=draft.AddNode(GraphNodeTypes.SetInt,x+250,y);draft.SetProperties(set,"",variable,value);
                draft.Connect(condition,port,set);draft.Connect(set,"out",next);
            }
            return condition;
        }
        var angularCondition=Condition(GraphNodeTypes.BranchAngularSpeed3D,angular,end,800,1200);
        var linearCondition=Condition(GraphNodeTypes.BranchLinearSpeed3D,linear,angularCondition,300,1200);
        var readLinear=draft.AddNode(GraphNodeTypes.ReadLinearSpeed3D,300,1420);
        var readAngular=draft.AddNode(GraphNodeTypes.ReadAngularSpeed3D,550,1420);
        draft.SetProperties(readLinear,"",controlled.Id,0,otherEntity:linearValue);
        draft.SetProperties(readAngular,"",controlled.Id,0,otherEntity:angularValue);
        draft.Connect(timer,"out",readLinear);draft.Connect(readLinear,"out",readAngular);draft.Connect(readAngular,"out",linearCondition);
        draft.Move(end,1300,1050);
        await SaveSceneGraphAsync(project with {ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        scene=SceneHud.Write(scene,new HudDocument
        {
            Version=1,
            Texts=
            [
                new HudText {Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,
                    OffsetX=20,OffsetY=16,Width=480,Height=42,FontSize=25,Color="#DEFAF6"},
                new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Physics3DLabMotionHint"),Anchor=HudAnchor.TopLeft,
                    OffsetX=20,OffsetY=58,Width=650,Height=34,FontSize=17,Color="#C4D7EB"},
                new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Physics3DLabLinearState")+": ",Anchor=HudAnchor.TopRight,
                    OffsetX=18,OffsetY=96,Width=270,Height=32,FontSize=17,Color="#C4D7EB",
                    Binding=new HudBinding {Source=HudValueSource.GraphInt,VariableId=linear}},
                new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Physics3DLabAngularState")+": ",Anchor=HudAnchor.TopRight,
                    OffsetX=18,OffsetY=130,Width=270,Height=32,FontSize=17,Color="#C4D7EB",
                    Binding=new HudBinding {Source=HudValueSource.GraphInt,VariableId=angular}},
                new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Physics3DLabLinearValue")+": ",Anchor=HudAnchor.TopRight,
                    OffsetX=18,OffsetY=164,Width=270,Height=32,FontSize=17,Color="#C4D7EB",
                    Binding=new HudBinding {Source=HudValueSource.GraphInt,VariableId=linearValue}},
                new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Physics3DLabAngularValue")+": ",Anchor=HudAnchor.TopRight,
                    OffsetX=18,OffsetY=198,Width=270,Height=32,FontSize=17,Color="#C4D7EB",
                    Binding=new HudBinding {Source=HudValueSource.GraphInt,VariableId=angularValue}},
                new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Physics3DLabHint"),Anchor=HudAnchor.BottomLeft,
                    OffsetX=20,OffsetY=16,Width=620,Height=34,FontSize=17,Color="#C4D7EB"}
            ]
        });
        ProjectMeshAssets.ValidateCatalog(stage,[scene]);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Physics3DLabInstructions")+"\n");
        return scene;
    }

    /// <summary>Generate a unit-radius UV sphere with unique poles and outward triangles, no external assets.</summary>
    private static string BuildLaboratorySphere()
    {
        const int slices=16,rings=8;
        var text=new StringBuilder("# Project Forge original laboratory sphere\nv 0 1 0\n");
        for(int ring=1;ring<rings;ring++)
        {
            double theta=Math.PI*ring/rings;
            for(int slice=0;slice<slices;slice++)
            {
                double phi=2*Math.PI*slice/slices;
                text.AppendLine(FormattableString.Invariant($"v {Math.Sin(theta)*Math.Cos(phi):R} {Math.Cos(theta):R} {Math.Sin(theta)*Math.Sin(phi):R}"));
            }
        }
        int bottom=2+(rings-1)*slices;
        text.AppendLine("v 0 -1 0");
        int Index(int ring,int slice)=>2+(ring-1)*slices+slice%slices;
        void Face(int a,int b,int c)=>text.AppendLine(string.Create(CultureInfo.InvariantCulture,$"f {a} {b} {c}"));
        for(int slice=0;slice<slices;slice++)
        {
            Face(1,Index(1,slice+1),Index(1,slice));
            for(int ring=1;ring<rings-1;ring++)
            {
                Face(Index(ring,slice),Index(ring,slice+1),Index(ring+1,slice));
                Face(Index(ring,slice+1),Index(ring+1,slice+1),Index(ring+1,slice));
            }
            Face(bottom,Index(rings-1,slice),Index(rings-1,slice+1));
        }
        return text.ToString();
    }
}
