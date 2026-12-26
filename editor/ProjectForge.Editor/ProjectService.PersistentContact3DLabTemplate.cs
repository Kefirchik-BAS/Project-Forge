using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Stage an editable, self-contained drop test comparing Jolt's raw and persistent pair snapshots.</summary>
    private static async Task<ForgeSceneManifest> Build3DPersistentContactLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        var floor=new ScenePrimitive3D(Guid.NewGuid(),EditorLocalization.Get("PersistentContactLabFloor"),true,"cube",
            new(0,-.3f,0),Vector3.Zero,new(5,.6f,5),0x526B83);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var sphere=new ScenePrimitive3D(Guid.NewGuid(),EditorLocalization.Get("PersistentContactLabBall"),true,"sphere",
            new(0,2.4f,0),Vector3.Zero,new(1.2f),0xEAC76B);
        sphere=sphere with {Body=SceneBody3D.DefaultFor(sphere) with {Motion="dynamic",Density=1}};
        var basePlane=new ScenePrimitive3D(Guid.NewGuid(),EditorLocalization.Get("Lab3DGround"),true,"plane",
            new(0,-.61f,0),Vector3.Zero,new(10,1,10),0x294154);
        scene=ScenePrimitives3D.Write(scene with {Name=EditorLocalization.Get("Template3DPersistentContactLab")},[basePlane,floor,sphere]);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(7,5.5f,9),new(0,1.3f,0),48,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.46f,.58f,-35,55));
        var launch=new HudButton{Id=Guid.NewGuid(),Text=EditorLocalization.Get("PersistentContactLabLaunch"),Anchor=HudAnchor.TopRight,
            OffsetX=18,OffsetY=16,Width=210,Height=44,FontSize=19,Color="#FFFFFF",Background="#456888"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[launch],Texts=[]});
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneButtons:GraphButtons(scene),sceneObjects3D:GraphObjects3D(scene),
            dynamicBodies3D:GraphDynamicBodies3D(scene),physicalBodies3D:GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var active=draft.AddVariable(EditorLocalization.Get("PersistentContactLabActive"),0);
        var raw=draft.AddVariable(EditorLocalization.Get("PersistentContactLabRaw"),0);
        var begins=draft.AddVariable(EditorLocalization.Get("PersistentContactLabBegins"),0);
        var ends=draft.AddVariable(EditorLocalization.Get("PersistentContactLabEnds"),0);
        Guid Node(string type,int x,int y,Guid? target,int number,int secondary=0)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",target,number,secondaryValue:secondary);
            return id;
        }
        // Query the exact pair once per fixed tick; event counters measure transitions, not contact duration.
        Guid Pair(string type,int mode,int x,int y)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",sphere.Id,mode,otherEntity:floor.Id);
            return id;
        }
        var state=Pair(GraphNodeTypes.BranchPersistentContact3D,0,300,120);
        var rawState=Pair(GraphNodeTypes.BranchLastContact3D,0,1050,120);
        var begin=Pair(GraphNodeTypes.ContactEnter3D,0,1600,500);
        var finish=Pair(GraphNodeTypes.ContactExit3D,0,1600,680);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Connect(start,"out",state);draft.Connect(timer,"out",state);
        foreach(var hit in new[]{true,false})
        {
            int y=hit?50:235;
            string port=hit?"true":"false";
            var set=Node(GraphNodeTypes.SetInt,550,y,active,hit?1:0);
            var tint=Node(GraphNodeTypes.SetColor3D,800,y,floor.Id,hit?0x68C69B:0x526B83);
            draft.Connect(state,port,set);draft.Connect(set,"out",tint);draft.Connect(tint,"out",rawState);
            var setRaw=Node(GraphNodeTypes.SetInt,1325,y,raw,hit?1:0);
            draft.Connect(rawState,port,setRaw);draft.Connect(setRaw,"out",end);
        }
        // Transition counters are separate event roots, not polled conditions.
        var incrementBegin=Node(GraphNodeTypes.AddInt,1875,500,begins,1);
        var incrementEnd=Node(GraphNodeTypes.AddInt,1875,680,ends,1);
        var eventEnd=draft.AddNode(GraphNodeTypes.End,2150,600);
        draft.Connect(begin,"out",incrementBegin);draft.Connect(incrementBegin,"out",eventEnd);
        draft.Connect(finish,"out",incrementEnd);draft.Connect(incrementEnd,"out",eventEnd);
        draft.Move(end,1600,120);
        // Launch only on an active pair; the keyboard and HUD share the same physically bounded action.
        var key=draft.AddNode(GraphNodeTypes.KeyDown,40,520);draft.SetProperties(key,"J",null,0);
        var click=Node(GraphNodeTypes.UiClick,40,700,launch.Id,0);
        var canLaunch=Pair(GraphNodeTypes.BranchPersistentContact3D,0,300,600);
        var velocity=Node(GraphNodeTypes.SetVelocity3D,575,565,sphere.Id,0,80);
        var launchEnd=draft.AddNode(GraphNodeTypes.End,850,620);
        draft.Connect(key,"out",canLaunch);draft.Connect(click,"out",canLaunch);
        draft.Connect(canLaunch,"true",velocity);draft.Connect(velocity,"out",launchEnd);draft.Connect(canLaunch,"false",launchEnd);

        HudText Counter(string label,Guid variable,int y,string color)=>new()
        {
            Id=Guid.NewGuid(),Text=EditorLocalization.Get(label)+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=y,
            Width=420,Height=36,FontSize=19,Color=color,Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=variable}
        };
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[launch],Texts=[
            new HudText{Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=16,Width=580,Height=40,FontSize=22,Color="#DEFAF6"},
            Counter("PersistentContactLabActive",active,60,"#A6F0C3"),
            Counter("PersistentContactLabRaw",raw,96,"#C4D7EB"),
            Counter("PersistentContactLabBegins",begins,132,"#F4E2AC"),
            Counter("PersistentContactLabEnds",ends,168,"#E5B8F4"),
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("PersistentContactLabHint"),Anchor=HudAnchor.BottomLeft,
                OffsetX=18,OffsetY=16,Width=850,Height=40,FontSize=17,Color="#D0DBEB"}
        ]});
        await SaveSceneGraphAsync(project with {ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("PersistentContactLabInstructions")+"\n");
        return scene;
    }
}
