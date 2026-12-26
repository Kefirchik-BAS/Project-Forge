using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A self-contained, editable comparison of rigid distance and damped spring constraints.</summary>
    private static async Task<ForgeSceneManifest> Build3DJointLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        const int Green=0x75D9A4,Pink=0xDE80B6;
        ScenePrimitive3D Shape(string key,string kind,Vector3 position,Vector3 size,int colour)=>
            new(Guid.NewGuid(),EditorLocalization.Get(key),true,kind,position,Vector3.Zero,size,colour);
        var floor=Shape("Joint3DLabFloor","cube",new(0,-.4f,0),new(13,.8f,7),0x526B83);
        floor=floor with{Body=SceneBody3D.DefaultFor(floor)};
        var pin=Shape("Joint3DLabRigidPin","cube",new(-3.2f,4.8f,0),new(.45f),Green);
        pin=pin with{Body=SceneBody3D.DefaultFor(pin)};
        var springPin=Shape("Joint3DLabSpringPin","cube",new(3.2f,4.8f,0),new(.45f),Pink);
        springPin=springPin with{Body=SceneBody3D.DefaultFor(springPin)};
        var rod=Shape("Joint3DLabRigidBall","sphere",new(-3.2f,2.8f,0),new(.8f),Green);
        rod=rod with{Body=SceneBody3D.DefaultFor(rod) with{Motion="dynamic",Density=1,LinearDamping=.25f}};
        var bob=Shape("Joint3DLabSpringBall","sphere",new(3.2f,2.8f,0),new(.8f),Pink);
        bob=bob with{Body=SceneBody3D.DefaultFor(bob) with{Motion="dynamic",Density=1,LinearDamping=.25f}};
        pin=pin with{Joint=new(rod.Id,2)};
        springPin=springPin with{Joint=new(bob.Id,2,Hertz:2,DampingRatio:.35f)};
        var beam=Shape("Joint3DLabBeam","cube",new(0,5.08f,0),new(8,.15f,.35f),0x748DA4);
        var greenPad=Shape("Joint3DLabPad","cube",new(-3.2f,.025f,0),new(3.4f,.05f,3.8f),0x396654);
        var pinkPad=Shape("Joint3DLabPad","cube",new(3.2f,.025f,0),new(3.4f,.05f,3.8f),0x75445F);
        var rigidRest=Shape("Joint3DLabRest","cube",new(-3.2f,2.8f,-.65f),new(1.7f,.06f,.06f),Green);
        var springRest=Shape("Joint3DLabRest","cube",new(3.2f,2.8f,-.65f),new(1.7f,.06f,.06f),Pink);
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Template3DJointLab")},[floor,pin,springPin,rod,bob,beam,greenPad,pinkPad,rigidRest,springRest]);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(3.4f,6.6f,15.2f),new(0,2.35f,0),48,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.48f,.58f,-35,55));
        var launch=new HudButton{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Joint3DLabLaunch"),Anchor=HudAnchor.TopRight,
            OffsetX=18,OffsetY=16,Width=235,Height=44,FontSize=18,Color="#FFFFFF",Background="#456888"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[launch],Texts=[]});
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneButtons:GraphButtons(scene),sceneObjects3D:GraphObjects3D(scene),
            dynamicBodies3D:GraphDynamicBodies3D(scene),physicalBodies3D:GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var rigidSpeed=draft.AddVariable(EditorLocalization.Get("Joint3DLabRigidSpeed"),0);
        var springSpeed=draft.AddVariable(EditorLocalization.Get("Joint3DLabSpringSpeed"),0);
        var launches=draft.AddVariable(EditorLocalization.Get("Joint3DLabCount"),0);
        Guid Node(string type,int x,int y,Guid? target,int number,int secondary=0,Guid? variable=null)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",target,number,secondaryValue:secondary,otherEntity:variable);
            return id;
        }
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,230);draft.SetProperties(timer,"",null,3,repeat:true);
        var readRod=Node(GraphNodeTypes.ReadLinearSpeed3D,320,100,rod.Id,0,variable:rigidSpeed);
        var readSpring=Node(GraphNodeTypes.ReadLinearSpeed3D,590,100,bob.Id,0,variable:springSpeed);
        draft.Connect(start,"out",readRod);draft.Connect(timer,"out",readRod);
        draft.Connect(readRod,"out",readSpring);draft.Connect(readSpring,"out",end);
        // Same initial velocity on both bodies isolates the effect of rigid versus compliant distance.
        var key=draft.AddNode(GraphNodeTypes.KeyDown,40,440);draft.SetProperties(key,"J",null,0);
        var click=Node(GraphNodeTypes.UiClick,40,620,launch.Id,0);
        var driveRod=Node(GraphNodeTypes.SetVelocity3D,320,470,rod.Id,30,-60);
        var driveSpring=Node(GraphNodeTypes.SetVelocity3D,590,470,bob.Id,30,-60);
        var count=Node(GraphNodeTypes.AddInt,860,470,launches,1);
        draft.Connect(key,"out",driveRod);draft.Connect(click,"out",driveRod);
        draft.Connect(driveRod,"out",driveSpring);draft.Connect(driveSpring,"out",count);draft.Connect(count,"out",end);
        draft.Move(end,1150,260);
        HudText Counter(string key,Guid variable,int y,string color)=>new(){Id=Guid.NewGuid(),Text=EditorLocalization.Get(key)+": ",
            Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=y,Width=480,Height=34,FontSize=18,Color=color,
            Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=variable}};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[launch],Texts=[
            new HudText{Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=16,Width=590,Height=40,FontSize=22,Color="#DEFAF6"},
            Counter("Joint3DLabRigidSpeed",rigidSpeed,58,"#A6F0C3"),
            Counter("Joint3DLabSpringSpeed",springSpeed,92,"#F5BBDF"),
            Counter("Joint3DLabCount",launches,126,"#C4D7EB"),
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Joint3DLabHint"),Anchor=HudAnchor.BottomLeft,
                OffsetX=18,OffsetY=16,Width=900,Height=52,FontSize=17,Color="#D0DBEB"}
        ]});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Joint3DLabInstructions")+"\n");
        return scene;
    }
}
