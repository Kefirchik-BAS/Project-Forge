using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Show mutual category acceptance and both rejection directions, with a solid lower catcher.</summary>
    private static async Task<ForgeSceneManifest> Build3DCollisionFilterLabAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        var items=new List<ScenePrimitive3D>();
        ScenePrimitive3D Shape(string key,string kind,Vector3 position,Vector3 size,int colour)=>
            new(Guid.NewGuid(),EditorLocalization.Get(key),true,kind,position,Vector3.Zero,size,colour);
        var catcher=Shape("CollisionFilterLabCatch","cube",new(0,-1.5f,0),new(10,.4f,5),0x526B83);
        catcher=catcher with{Body=SceneBody3D.DefaultFor(catcher) with{CollisionLayer=6,CollisionMask=6}};
        items.Add(catcher);
        var pads=new ScenePrimitive3D[3];var balls=new ScenePrimitive3D[3];
        string[] labels=["CollisionFilterLabAllowed","CollisionFilterLabOutbound","CollisionFilterLabInbound"];
        int[] colours=[0x68C69B,0xEAC76B,0xE58BA7];
        for(int i=0;i<3;i++)
        {
            float x=(i-1)*3;
            var pad=Shape("CollisionFilterLabUpper","cube",new(x,.8f,0),new(1.65f,.3f,1.65f),0x70849A);
            pad=pad with{Name=pad.Name+" "+(i+1),Body=SceneBody3D.DefaultFor(pad) with{CollisionLayer=7,CollisionMask=4}};
            var ball=Shape(labels[i],"sphere",new(x,3,0),new(.9f),colours[i]);
            ball=ball with{Body=SceneBody3D.DefaultFor(ball) with{Motion="dynamic",Density=1,
                CollisionLayer=i==2?1u:2u,CollisionMask=i==1?64u:192u}};
            pads[i]=pad;balls[i]=ball;items.Add(pad);items.Add(ball);
        }
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Template3DCollisionFilterLab")},items);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(5,3.8f,13),new(0,.5f,0),47,.1f,70));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.48f,.58f,-35,55));
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:GraphObjects3D(scene),
            dynamicBodies3D:GraphDynamicBodies3D(scene),physicalBodies3D:GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        draft.Connect(start,"out",end);
        string[] counters=["CollisionFilterLabTopCount","CollisionFilterLabGoldCount","CollisionFilterLabPinkCount","CollisionFilterLabUnexpected"];
        var variables=counters.Select(key=>draft.AddVariable(EditorLocalization.Get(key),0)).ToArray();
        // True contact transitions are counted once; excluded pairs have their own counter, not a hardcoded zero.
        void OnContact(ScenePrimitive3D ball,ScenePrimitive3D platform,Guid counter,int y,bool tint)
        {
            var root=draft.AddNode(GraphNodeTypes.ContactEnter3D,40,y);
            draft.SetProperties(root,"",ball.Id,0,otherEntity:platform.Id);
            var add=draft.AddNode(GraphNodeTypes.AddInt,350,y);draft.SetProperties(add,"",counter,1);
            draft.Connect(root,"out",add);
            if(tint)
            {
                var color=draft.AddNode(GraphNodeTypes.SetColor3D,650,y);draft.SetProperties(color,"",platform.Id,0x68C69B);
                draft.Connect(add,"out",color);draft.Connect(color,"out",end);
            }
            else draft.Connect(add,"out",end);
        }
        OnContact(balls[0],pads[0],variables[0],230,true);
        OnContact(balls[1],catcher,variables[1],410,false);
        OnContact(balls[2],catcher,variables[2],590,false);
        OnContact(balls[1],pads[1],variables[3],770,false);
        OnContact(balls[2],pads[2],variables[3],950,false);
        draft.Move(end,960,300);
        var texts=new List<HudText> {new(){Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,
            OffsetX=18,OffsetY=16,Width=580,Height=40,FontSize=22,Color="#DEFAF6"}};
        string[] hudColors=["#A6F0C3","#F4E2AC","#E5B8F4","#F7CED1"];
        for(int i=0;i<counters.Length;i++)
            texts.Add(new(){Id=Guid.NewGuid(),Text=EditorLocalization.Get(counters[i])+": ",Anchor=HudAnchor.TopLeft,
                OffsetX=18,OffsetY=60+i*36,Width=460,Height=36,FontSize=19,Color=hudColors[i],
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=variables[i]}});
        texts.Add(new(){Id=Guid.NewGuid(),Text=EditorLocalization.Get("CollisionFilterLabHint"),Anchor=HudAnchor.BottomLeft,
            OffsetX=18,OffsetY=16,Width=850,Height=40,FontSize=17,Color="#D0DBEB"});
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=texts.ToArray()});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("CollisionFilterLabInstructions")+"\n");
        return scene;
    }
}
