using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Create an editable trigger demonstration with a true non-solid volume, visible markers and independently filtered visitors.</summary>
    private static async Task<ForgeSceneManifest> Build3DSensorLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        const int Purple=0x9875CF,Green=0x68C69B,Gold=0xEAC76B;
        ScenePrimitive3D Shape(string key,string kind,Vector3 position,Vector3 size,int colour)=>
            new(Guid.NewGuid(),EditorLocalization.Get(key),true,kind,position,Vector3.Zero,size,colour);
        var floor=Shape("Sensor3DLabFloor","cube",new(0,-.5f,0),new(9,1,6),0x526B83);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var trigger=Shape("Sensor3DLabZone","cube",new(0,2,0),new(6,.6f,3.8f),Purple);
        trigger=trigger with{Body=SceneBody3D.DefaultFor(trigger) with{Sensor=true,CollisionLayer=7,CollisionMask=4}};
        var visitor=Shape("Sensor3DLabGreen","sphere",new(-1.6f,4,0),Vector3.One,Green);
        visitor=visitor with{Body=SceneBody3D.DefaultFor(visitor) with{Motion="dynamic",Density=1,CollisionLayer=2}};
        var filtered=Shape("Sensor3DLabGold","sphere",new(1.6f,4,0),Vector3.One,Gold);
        filtered=filtered with{Body=SceneBody3D.DefaultFor(filtered) with{Motion="dynamic",Density=1,CollisionLayer=1}};
        // The wireframe-like marker rails have no colliders and stay visible while the opaque sensor volume is hidden.
        var marker=Shape("Sensor3DLabMarker","cube",new(0,2,1.9f),new(6,.09f,.09f),Purple);
        var back=Shape("Sensor3DLabMarker","cube",new(0,2,-1.9f),new(6,.09f,.09f),Purple);
        var left=Shape("Sensor3DLabMarker","cube",new(-3,2,0),new(.09f,.09f,3.8f),Purple);
        var right=Shape("Sensor3DLabMarker","cube",new(3,2,0),new(.09f,.09f,3.8f),Purple);
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Template3DSensorLab")},[floor,trigger,visitor,filtered,marker,back,left,right]);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(6.6f,5.3f,10.5f),new(0,1.5f,0),48,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.48f,.58f,-35,55));
        var launch=new HudButton{Id=Guid.NewGuid(),Text=EditorLocalization.Get("Sensor3DLabLaunch"),Anchor=HudAnchor.TopRight,
            OffsetX=18,OffsetY=16,Width=220,Height=44,FontSize=19,Color="#FFFFFF",Background="#456888"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[launch],Texts=[]});
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneButtons:GraphButtons(scene),sceneObjects3D:GraphObjects3D(scene),
            dynamicBodies3D:GraphDynamicBodies3D(scene),physicalBodies3D:GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        string[] counters=["Sensor3DLabActive","Sensor3DLabBegins","Sensor3DLabEnds","Sensor3DLabExcluded","Sensor3DLabLandings"];
        var variables=counters.Select(key=>draft.AddVariable(EditorLocalization.Get(key),0)).ToArray();
        Guid Node(string type,int x,int y,Guid? target,int number,int secondary=0,bool visible=true)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",target,number,secondaryValue:secondary,visible:visible);
            return id;
        }
        Guid Pair(string type,Guid first,Guid second,int mode,int x,int y)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",first,mode,otherEntity:second);
            return id;
        }
        var hide=Node(GraphNodeTypes.SetVisible3D,285,40,trigger.Id,0,visible:false);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,235);draft.SetProperties(timer,"",null,1,repeat:true);
        var state=Pair(GraphNodeTypes.BranchSensorContact3D,trigger.Id,visitor.Id,0,530,150);
        draft.Connect(start,"out",hide);draft.Connect(hide,"out",state);draft.Connect(timer,"out",state);
        foreach(bool inside in new[]{true,false})
        {
            var set=Node(GraphNodeTypes.SetInt,790,inside?45:245,variables[0],inside?1:0);
            draft.Connect(state,inside?"true":"false",set);draft.Connect(set,"out",end);
        }
        // Begin/end counters are native event roots; the independent condition reads current active state.
        void OnEvent(string type,Guid first,Guid second,Guid counter,int y,int? tint=null)
        {
            var entry=Pair(type,first,second,0,40,y);var add=Node(GraphNodeTypes.AddInt,350,y,counter,1);
            draft.Connect(entry,"out",add);
            if(tint is int colour)
            {
                var shade=Node(GraphNodeTypes.SetColor3D,660,y,marker.Id,colour);
                draft.Connect(add,"out",shade);draft.Connect(shade,"out",end);
            }
            else draft.Connect(add,"out",end);
        }
        OnEvent(GraphNodeTypes.SensorEnter3D,trigger.Id,visitor.Id,variables[1],430,Green);
        OnEvent(GraphNodeTypes.SensorExit3D,trigger.Id,visitor.Id,variables[2],610,Purple);
        OnEvent(GraphNodeTypes.SensorEnter3D,trigger.Id,filtered.Id,variables[3],790);
        OnEvent(GraphNodeTypes.ContactEnter3D,floor.Id,visitor.Id,variables[4],970);
        OnEvent(GraphNodeTypes.ContactEnter3D,floor.Id,filtered.Id,variables[4],1150);
        // Relaunch only the green sphere from a real persistent solid floor pair.
        var key=draft.AddNode(GraphNodeTypes.KeyDown,40,1330);draft.SetProperties(key,"J",null,0);
        var click=Node(GraphNodeTypes.UiClick,40,1510,launch.Id,0);
        var grounded=Pair(GraphNodeTypes.BranchPersistentContact3D,visitor.Id,floor.Id,0,350,1420);
        var velocity=Node(GraphNodeTypes.SetVelocity3D,650,1380,visitor.Id,0,80);
        draft.Connect(key,"out",grounded);draft.Connect(click,"out",grounded);
        draft.Connect(grounded,"true",velocity);draft.Connect(velocity,"out",end);draft.Connect(grounded,"false",end);
        draft.Move(end,1080,600);
        var texts=new List<HudText>{new(){Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,
            OffsetX=18,OffsetY=16,Width=580,Height=40,FontSize=22,Color="#DEFAF6"}};
        string[] colours=["#A6F0C3","#B9F0D8","#E5B8F4","#F4E2AC","#C4D7EB"];
        for(int i=0;i<counters.Length;i++)
            texts.Add(new(){Id=Guid.NewGuid(),Text=EditorLocalization.Get(counters[i])+": ",Anchor=HudAnchor.TopLeft,
                OffsetX=18,OffsetY=60+i*35,Width=450,Height=35,FontSize=19,Color=colours[i],
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=variables[i]}});
        texts.Add(new(){Id=Guid.NewGuid(),Text=EditorLocalization.Get("Sensor3DLabHint"),Anchor=HudAnchor.BottomLeft,
            OffsetX=18,OffsetY=16,Width=880,Height=40,FontSize=17,Color="#D0DBEB"});
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[launch],Texts=texts.ToArray()});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("Sensor3DLabInstructions")+"\n");
        return scene;
    }
}
