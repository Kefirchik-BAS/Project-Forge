using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Build a reproducible 3D sphere query with two body filters and keyboard-controlled native motion.</summary>
    private static async Task<ForgeSceneManifest> Build3DSphereLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        const float radius=1.8f;
        ScenePrimitive3D Shape(string key,string kind,Vector3 position,Vector3 size,int colour)=>
            new(Guid.NewGuid(),EditorLocalization.Get(key),true,kind,position,Vector3.Zero,size,colour);
        var center=Shape("Sphere3DLabCenter","cube",new(0,.8f,0),new(.25f),0x6CE1E6);
        var block=Shape("Sphere3DLabStatic","cube",new(0,.8f,1.3f),new(.65f),0xDC845B);
        block=block with{Body=SceneBody3D.DefaultFor(block)};
        var mover=Shape("Sphere3DLabMover","cube",new(-3.2f,.8f,0),new(.7f),0xE8D66B);
        mover=mover with{Body=SceneBody3D.DefaultFor(mover) with{Motion="dynamic",GravityFactor=0,LinearDamping=0}};
        var floor=Shape("Lab3DGround","plane",new(0,-.02f,0),new(10,1,7),0x304B62);
        var items=new List<ScenePrimitive3D>{floor,center,block,mover};
        // Flat non-colliding dashes mark the initial projection, independent of the actual sphere.
        for(int i=0;i<16;i++)
        {
            float angle=i*MathF.Tau/16;
            var dash=Shape("Sphere3DLabGuide","cube",new(MathF.Cos(angle)*radius,.04f,MathF.Sin(angle)*radius),
                new(.38f,.06f,.09f),0x6BA7A9);
            items.Add(dash with{Name=dash.Name+" "+(i+1),Rotation=new(0,90-angle*180/MathF.PI,0)});
        }
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Sphere3DLabTitle")},items.ToArray());
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(7,7,9),new(0,.5f,0),50,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.45f,.55f,-35,55));
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:GraphObjects3D(scene),dynamicBodies3D:GraphDynamicBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var all=draft.AddVariable(EditorLocalization.Get("Sphere3DLabAll"),-1);
        var dynamicCount=draft.AddVariable(EditorLocalization.Get("Sphere3DLabDynamic"),-1);
        Guid Read(Guid variable,int mask,int x)
        {
            var id=draft.AddNode(GraphNodeTypes.ReadSphereCount3D,x,120);
            draft.SetProperties(id,"",center.Id,mask,secondaryValue:18,otherEntity:variable);return id;
        }
        var readAll=Read(all,3,300);var readDynamic=Read(dynamicCount,2,550);
        var branch=draft.AddNode(GraphNodeTypes.BranchSphere3D,800,120);
        draft.SetProperties(branch,"",center.Id,2,secondaryValue:18);
        draft.Connect(start,"out",readAll);draft.Connect(readAll,"out",readDynamic);draft.Connect(readDynamic,"out",branch);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);
        draft.SetProperties(timer,"",null,3,repeat:true);draft.Connect(timer,"out",readAll);
        void Branch(string port,bool inside,int y)
        {
            var tint=draft.AddNode(GraphNodeTypes.SetColor3D,1050,y);
            draft.SetProperties(tint,"",center.Id,inside?0x68C69B:0x6CE1E6);
            var message=draft.AddNode(GraphNodeTypes.Message,1300,y);
            draft.SetProperties(message,EditorLocalization.Get(inside?"Sphere3DLabEntered":"Sphere3DLabOutside"),null,0);
            draft.Connect(branch,port,tint);draft.Connect(tint,"out",message);draft.Connect(message,"out",end);
        }
        Branch("true",true,60);Branch("false",false,260);
        // Physical key events use the real solver rather than changing the authored cube pose.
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
        draft.Move(end,1560,300);
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[
            new HudText{Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=16,Width=480,Height=40,FontSize=24,Color="#DEFAF6"},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Sphere3DLabAll")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=56,
                Width=480,Height=36,FontSize=19,Color="#F4E2AC",Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=all}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Sphere3DLabDynamic")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=92,
                Width=480,Height=36,FontSize=19,Color="#F4E2AC",Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=dynamicCount}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Sphere3DLabHint"),Anchor=HudAnchor.BottomLeft,OffsetX=18,OffsetY=16,
                Width=780,Height=40,FontSize=17,Color="#D0DBEB"}
        ]});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Sphere3DLabInstructions")+"\n");
        return scene;
    }
}
