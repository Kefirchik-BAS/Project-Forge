using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Show an exact solver contact between an editable dynamic cube and a static wall.</summary>
    private static async Task<ForgeSceneManifest> Build3DContactLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        ScenePrimitive3D Shape(string key,string kind,Vector3 position,Vector3 size,int colour)=>
            new(Guid.NewGuid(),EditorLocalization.Get(key),true,kind,position,Vector3.Zero,size,colour);
        var floor=Shape("Lab3DGround","plane",new(0,-.02f,0),new(10,1,7),0x304B62);
        var guide=Shape("Contact3DLabGuide","cube",new(-1.1f,.025f,0),new(5,.05f,.12f),0x6BA7A9);
        var wall=Shape("Contact3DLabWall","cube",new(1,.8f,0),new(.8f,1.6f,2),0xDC845B);
        wall=wall with{Body=SceneBody3D.DefaultFor(wall)};
        var mover=Shape("Contact3DLabMover","cube",new(-2.2f,.8f,0),new(.8f),0xE8D66B);
        mover=mover with{Body=SceneBody3D.DefaultFor(mover) with{Motion="dynamic",GravityFactor=0,LinearDamping=0}};
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Contact3DLabTitle")},[floor,guide,wall,mover]);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(7,6,9),new(0,.5f,0),50,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.45f,.55f,-35,55));
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:GraphObjects3D(scene),
            dynamicBodies3D:GraphDynamicBodies3D(scene),physicalBodies3D:GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var state=draft.AddVariable(EditorLocalization.Get("Contact3DLabState"),-1);
        var branch=draft.AddNode(GraphNodeTypes.BranchLastContact3D,300,120);
        draft.SetProperties(branch,"",mover.Id,0,otherEntity:wall.Id);
        draft.Connect(start,"out",branch);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Connect(timer,"out",branch);
        // Branches assign a bounded HUD value and tint from the same exact snapshot.
        void ContactBranch(string port,bool hit,int y)
        {
            var set=draft.AddNode(GraphNodeTypes.SetInt,550,y);
            draft.SetProperties(set,"",state,hit?1:0);
            var tint=draft.AddNode(GraphNodeTypes.SetColor3D,800,y);
            draft.SetProperties(tint,"",wall.Id,hit?0x68C69B:0xDC845B);
            var message=draft.AddNode(GraphNodeTypes.Message,1050,y);
            draft.SetProperties(message,EditorLocalization.Get(hit?"Contact3DLabHit":"Contact3DLabMiss"),null,0);
            draft.Connect(branch,port,set);draft.Connect(set,"out",tint);draft.Connect(tint,"out",message);
            draft.Connect(message,"out",end);
        }
        ContactBranch("true",true,65);ContactBranch("false",false,260);
        // Native body velocity changes on physical key edges, never by teleporting authored geometry.
        void Motion(string key,string type,int velocity,int y)
        {
            var entry=draft.AddNode(type,40,y);draft.SetProperties(entry,key,null,0);
            var action=draft.AddNode(GraphNodeTypes.SetVelocity3D,300,y);
            draft.SetProperties(action,"",mover.Id,velocity);
            draft.Connect(entry,"out",action);draft.Connect(action,"out",end);
        }
        Motion("A",GraphNodeTypes.KeyDown,-30,470);Motion("D",GraphNodeTypes.KeyDown,30,640);
        Motion("A",GraphNodeTypes.KeyUp,0,810);Motion("D",GraphNodeTypes.KeyUp,0,980);
        Motion("X",GraphNodeTypes.KeyDown,0,1150);
        draft.Move(end,1300,300);
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[
            new HudText{Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=16,Width=580,Height=40,FontSize=24,Color="#DEFAF6"},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Contact3DLabState")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=56,
                Width=580,Height=36,FontSize=19,Color="#F4E2AC",Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=state}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Contact3DLabHint"),Anchor=HudAnchor.BottomLeft,OffsetX=18,OffsetY=16,
                Width=850,Height=40,FontSize=17,Color="#D0DBEB"}
        ]});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Contact3DLabInstructions")+"\n");
        return scene;
    }
}
