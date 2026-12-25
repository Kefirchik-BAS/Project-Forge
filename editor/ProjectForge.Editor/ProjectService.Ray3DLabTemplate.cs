using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Stage a geometric visibility laboratory with an editable graph and no external assets.</summary>
    private static async Task<ForgeSceneManifest> Build3DRayLabAsync(string stage, ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        ScenePrimitive3D Shape(string key, string kind, Vector3 position, Vector3 size, int color, float speed=0) =>
            new(Guid.NewGuid(),EditorLocalization.Get(key),true,kind,position,Vector3.Zero,size,color,ControlSpeed:speed);
        var origin=Shape("Ray3DLabOrigin","cube",new(-3,.8f,0),new(.45f),0x6CE1E6);
        var endPoint=Shape("Ray3DLabEndpoint","cube",new(3,.8f,0),new(.45f),0xE8E2A3,2.4f);
        var block=Shape("Ray3DLabBlock","cube",new(0,.8f,0),new(1.3f,1.6f,1.1f),0xDC845B);
        block=block with {Body=SceneBody3D.DefaultFor(block)};
        var floor=Shape("Lab3DGround","plane",new(0,-.02f,0),new(10,1,10),0x304B62);
        // Flat non-colliding guide is only an authoring reference to the original axis, not a live ray.
        var guide=Shape("Ray3DLabGuide","cube",new(0,.025f,0),new(6,.05f,.075f),0x6BA7A9);
        scene=ScenePrimitives3D.Write(scene with {Name=EditorLocalization.Get("Ray3DLabTitle")},[floor,guide,origin,endPoint,block]);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(8,7.5f,10),new(0,.7f,0),50,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.45f,.55f,-35,55));
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:GraphObjects3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var yes=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var state=draft.AddVariable(EditorLocalization.Get("Ray3DLabState"),-1);
        var ray=draft.AddNode(GraphNodeTypes.BranchRay3D,276,250);
        draft.SetProperties(ray,"",origin.Id,1,otherEntity:endPoint.Id);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,250);
        draft.SetProperties(timer,"",null,3,repeat:true);
        draft.Disconnect(start,"out");draft.Connect(start,"out",ray);draft.Connect(timer,"out",ray);
        void Branch(string port, Guid message, int value, string text, double y)
        {
            var set=draft.AddNode(GraphNodeTypes.SetInt,510,y);
            draft.SetProperties(set,"",state,value);
            var recolor=draft.AddNode(GraphNodeTypes.SetColor3D,740,y);
            draft.SetProperties(recolor,"",block.Id,value==1?0xDC845B:0x68C69B);
            draft.Move(message,970,y);draft.SetProperties(message,EditorLocalization.Get(text),null,0);
            draft.Connect(ray,port,set);draft.Connect(set,"out",recolor);draft.Connect(recolor,"out",message);draft.Connect(message,"out",end);
        }
        Branch("true",yes,1,"Ray3DLabHit",80);
        Branch("false",draft.AddNode(GraphNodeTypes.Message,740,440),0,"Ray3DLabMiss",440);
        // Hide/show only the collider's mesh; the spatial query keeps reporting the same real body.
        void Visibility(string key,bool visible,double y)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,y);
            draft.SetProperties(entry,key,null,0);
            var action=draft.AddNode(GraphNodeTypes.SetVisible3D,276,y);
            draft.SetProperties(action,"",block.Id,0,visible:visible);
            draft.Connect(entry,"out",action);draft.Connect(action,"out",end);
        }
        Visibility("H",false,650);Visibility("V",true,810);
        draft.Move(end,1200,250);
        scene=SceneHud.Write(scene,new HudDocument {Version=1,Texts=
        [
            new HudText {Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,
                OffsetX=18,OffsetY=16,Width=480,Height=40,FontSize=24,Color="#DEFAF6"},
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Ray3DLabState")+": ",Anchor=HudAnchor.TopLeft,
                OffsetX=18,OffsetY=56,Width=480,Height=36,FontSize=19,Color="#F4E2AC",
                Binding=new HudBinding {Source=HudValueSource.GraphInt,VariableId=state}},
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("Ray3DLabHint"),Anchor=HudAnchor.BottomLeft,
                OffsetX=18,OffsetY=16,Width=690,Height=40,FontSize=17,Color="#D0DBEB"}
        ]});
        // All graph writes go to the staged directory before atomic project publication.
        await SaveSceneGraphAsync(project with {ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Ray3DLabInstructions")+"\n");
        return scene;
    }
}
