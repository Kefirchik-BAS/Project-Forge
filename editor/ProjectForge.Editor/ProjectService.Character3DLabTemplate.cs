using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Build a simple bounded Jolt obstacle course with a fully editable capsule controller.</summary>
    private static async Task<ForgeSceneManifest> Build3DCharacterLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        ScenePrimitive3D Box(string label,Vector3 position,Vector3 size,int color,bool dynamic=false)=>
            new(Guid.NewGuid(),EditorLocalization.Get(label),true,"cube",position,Vector3.Zero,size,color,
                Body:new SceneBody3D(dynamic?"dynamic":"static","box",size/2,.5f,Vector3.Zero,700,.5f,0,1));
        var player=new ScenePrimitive3D(Guid.NewGuid(),EditorLocalization.Get("Character3DLabPlayer"),true,"cylinder",
            new(-4,1.05f,2),Vector3.Zero,new(1,2,1),0x6CE1E6,
            Body:new SceneBody3D("dynamic","capsule",new(.5f),.5f,Vector3.Zero,700,.2f,0,1,RotationLocks:5),
            Character:SceneCharacter3D.Default with{Acceleration=24,Braking=36,JumpBufferMs=120,CoyoteMs=100,CameraRelative=true});
        var items=new[]{
            player,Box("Physics3DLabFloor",new(0,-.5f,0),new(12,1,10),0x35495E),
            Box("Physics3DLabWall",new(-5.8f,1,0),new(.4f,2,10),0x637A91),
            Box("Physics3DLabWall",new(5.8f,1,0),new(.4f,2,10),0x637A91),
            Box("Physics3DLabWall",new(0,1,-4.8f),new(11.2f,2,.4f),0x637A91),
            Box("Physics3DLabWall",new(0,1,4.8f),new(11.2f,2,.4f),0x637A91),
            Box("Character3DLabPlatform",new(-1,.22f,2),new(1.7f,.44f,2),0xE2B46A),
            Box("Character3DLabPlatform",new(1.4f,.35f,2),new(1.7f,.7f,2),0xF5CC65),
            Box("Physics3DLabWall",new(0,1,-1.2f),new(.4f,2,4),0xDC845B),
            Box("Physics3DLabBox",new(3,.45f,-2),new(.9f),0xB9AFE5,true)
        };
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Template3DCharacterLab")},items);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(10,11,14),new(0,0,0),52,.1f,80,player.Id,HorizontalFollow:true,SmoothSeconds:.18f));
        // Bind a visible HUD value to the same actual support query used by the controller.
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:GraphObjects3D(scene),
            physicalBodies3D:GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var state=draft.AddVariable(EditorLocalization.Get("Character3DLabSupport"),-1);
        var branch=draft.AddNode(GraphNodeTypes.BranchGround3D,300,120);
        draft.SetProperties(branch,"",player.Id,3,secondaryValue:120,tertiaryValue:65);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Connect(start,"out",branch);draft.Connect(timer,"out",branch);
        void SupportBranch(string port,int value,int y)
        {
            var set=draft.AddNode(GraphNodeTypes.SetInt,550,y);
            draft.SetProperties(set,"",state,value);
            draft.Connect(branch,port,set);draft.Connect(set,"out",end);
        }
        SupportBranch("true",1,65);SupportBranch("false",0,260);
        draft.Move(end,840,160);
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[
            new HudText{Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=16,
                Width=480,Height=40,FontSize=24,Color="#DEFAF6"},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Character3DLabSupport")+": ",Anchor=HudAnchor.TopLeft,
                OffsetX=18,OffsetY=56,Width=480,Height=36,FontSize=19,Color="#F4E2AC",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=state}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Scene3DCharacterHelp"),Anchor=HudAnchor.BottomLeft,
                OffsetX=18,OffsetY=16,Width=740,Height=50,FontSize=17,Color="#C4D7EB"}
        ]});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Character3DLabInstructions")+"\n");
        return scene;
    }
}
