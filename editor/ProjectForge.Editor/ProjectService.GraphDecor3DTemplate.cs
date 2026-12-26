using System.Numerics;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Stage an editable, no-physics 3D demo of world-space graph motion, live measurement, and reset.</summary>
    private static async Task<ForgeSceneManifest> Build3DGraphDecorAsync(string stage,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        ScenePrimitive3D Shape(string label,string kind,Vector3 position,Vector3 size,int color,Vector3 rotation=default,Vector3 velocity=default)=>
            new(Guid.NewGuid(),EditorLocalization.Get(label),true,kind,position,rotation,size,color,AngularVelocity:velocity);
        var slider=Shape("GraphDecor3DSlider","cube",new(-2.4f,1.3f,0),new(.8f),0xF5C979,new(25,30,15),new(0,40,0));
        var spinner=Shape("GraphDecor3DSpinner","cube",new(0,1.4f,-2.1f),new(.7f,1.1f,.7f),0x71DFD9,new(0,30,30),new(0,60,0));
        var items=new[]{
            Shape("Lab3DGround","plane",new(0,-.02f,0),new(10,1,7),0x294154),
            Shape("Lab3DPlatform","cube",new(0,.35f,0),new(6,.7f,1.5f),0x526B83),
            Shape("GraphDecor3DMarker","cylinder",new(-2.4f,.78f,0),new(.9f,.16f,.9f),0x82C5A3),
            Shape("GraphDecor3DMarker","cylinder",new(2.4f,.78f,0),new(.9f,.16f,.9f),0x82C5A3),
            Shape("Lab3DPlatform","cube",new(0,.35f,-2.1f),new(1.7f,.7f,1.7f),0x526B83),
            slider,spinner
        };
        scene=ScenePrimitives3D.Write(scene with{Name=EditorLocalization.Get("Template3DGraphDecor")},items);
        scene=SceneCamera3D.Write(scene,new SceneCamera3D(new(7,5.4f,9),new(0,.6f,-.5f),46,.1f,60));
        scene=SceneLighting3D.Write(scene,new SceneLighting3D(.46f,.58f,-35,55));
        var reset=new HudButton{Id=Guid.NewGuid(),Text=EditorLocalization.Get("GraphDecorReset"),Anchor=HudAnchor.TopRight,
            OffsetX=18,OffsetY=16,Width=160,Height=44,FontSize=20,Color="#FFFFFF",Background="#456888"};
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[reset],Texts=[]});
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneButtons:GraphButtons(scene),sceneObjects3D:GraphObjects3D(scene),
            positionTargets3D:GraphPositionTargets3D(scene));
        var phase=draft.AddVariable(EditorLocalization.Get("GraphDecorPhase"),0);
        var measured=draft.AddVariable(EditorLocalization.Get("GraphDecor3DMeasured"),-24);
        var pulse=draft.AddVariable(EditorLocalization.Get("GraphDecor3DPulse"),70);
        var measuredYaw=draft.AddVariable(EditorLocalization.Get("GraphDecor3DYaw"),30);
        var measuredScale=draft.AddVariable(EditorLocalization.Get("GraphDecor3DScale"),70);
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        draft.SetProperties(message,EditorLocalization.Get("GraphDecor3DHint"),null,0);
        Guid Node(string type,int x,int y,Guid? target,int number,int secondary=0,int tertiary=0)
        {
            var id=draft.AddNode(type,x,y);
            draft.SetProperties(id,"",target,number,secondaryValue:secondary,tertiaryValue:tertiary);
            return id;
        }
        void Link(params Guid[] nodes)
        {
            for(int i=1;i<nodes.Length;i++)draft.Connect(nodes[i-1],"out",nodes[i]);
        }
        var timer=draft.AddNode(GraphNodeTypes.Timer,0,230);
        draft.SetProperties(timer,"",null,3,repeat:true);
        var read=draft.AddNode(GraphNodeTypes.ReadPosition3D,260,230);
        draft.SetProperties(read,"position_x",slider.Id,0,otherEntity:measured);
        // Observe native yaw and scale before the same event changes the spinner's horizontal size.
        var yaw=draft.AddNode(GraphNodeTypes.ReadPose3D,520,230);
        draft.SetProperties(yaw,"rotation_y_degrees",spinner.Id,0,otherEntity:measuredYaw);
        var scaleRead=draft.AddNode(GraphNodeTypes.ReadPose3D,780,230);
        draft.SetProperties(scaleRead,"scale_x_percent",spinner.Id,0,otherEntity:measuredScale);
        var branch=Node(GraphNodeTypes.BranchIntGe,1040,230,phase,48);
        var left=Node(GraphNodeTypes.Translate3D,1300,180,slider.Id,-1);
        var right=Node(GraphNodeTypes.Translate3D,1300,370,slider.Id,1);
        var shrink=Node(GraphNodeTypes.SubtractInt,1560,180,pulse,1);
        var grow=Node(GraphNodeTypes.AddInt,1560,370,pulse,1);
        var advance=Node(GraphNodeTypes.AddInt,1820,280,phase,1);
        var wrap=Node(GraphNodeTypes.BranchIntGe,2080,280,phase,96);
        var zero=Node(GraphNodeTypes.SetInt,2340,180,phase,0);
        var scale=draft.AddNode(GraphNodeTypes.SetScale3D,2600,280);
        draft.SetProperties(scale,"",spinner.Id,0,secondaryValue:110,operandVariable:pulse,tertiaryOperandVariable:pulse);
        var end=draft.AddNode(GraphNodeTypes.End,2860,280);
        Link(timer,read,yaw,scaleRead,branch);draft.Connect(branch,"true",left);draft.Connect(branch,"false",right);
        Link(left,shrink,advance,wrap);Link(right,grow,advance);
        draft.Connect(wrap,"true",zero);draft.Connect(wrap,"false",scale);Link(zero,scale,end);
        // R and HUD click use one reset chain; the authored rotating pose remains independent.
        var key=draft.AddNode(GraphNodeTypes.KeyDown,0,610);draft.SetProperties(key,"R",null,0);
        var click=Node(GraphNodeTypes.UiClick,0,790,reset.Id,0);
        var resetPosition=Node(GraphNodeTypes.SetPosition3D,260,700,slider.Id,-24,13,0);
        var resetScale=Node(GraphNodeTypes.SetScale3D,520,700,spinner.Id,70,110,70);
        var resetPhase=Node(GraphNodeTypes.SetInt,780,700,phase,0);
        var resetPulse=Node(GraphNodeTypes.SetInt,1040,700,pulse,70);
        var resetMeasured=Node(GraphNodeTypes.SetInt,1300,700,measured,-24);
        var resetMeasuredScale=Node(GraphNodeTypes.SetInt,1560,700,measuredScale,70);
        var resetYaw=draft.AddNode(GraphNodeTypes.ReadPose3D,1820,700);
        draft.SetProperties(resetYaw,"rotation_y_degrees",spinner.Id,0,otherEntity:measuredYaw);
        var resetEnd=draft.AddNode(GraphNodeTypes.End,2080,700);
        Link(key,resetPosition,resetScale,resetPhase,resetPulse,resetMeasured,resetMeasuredScale,resetYaw,resetEnd);Link(click,resetPosition);
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Buttons=[reset],Texts=[
            new HudText{Id=Guid.NewGuid(),Text=scene.Name,Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=16,Width=490,Height=42,FontSize=24,Color="#DEFAF6"},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("GraphDecorPhase")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=60,Width=340,Height=35,FontSize=19,Color="#F4E2AC",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=phase}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("GraphDecor3DMeasured")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=96,Width=340,Height=35,FontSize=19,Color="#C4D7EB",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=measured}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("GraphDecor3DYaw")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=132,Width=340,Height=35,FontSize=19,Color="#C4D7EB",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=measuredYaw}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("GraphDecor3DScale")+": ",Anchor=HudAnchor.TopLeft,OffsetX=18,OffsetY=168,Width=340,Height=35,FontSize=19,Color="#C4D7EB",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=measuredScale}},
            new HudText{Id=Guid.NewGuid(),Text=EditorLocalization.Get("GraphDecor3DHint"),Anchor=HudAnchor.BottomLeft,OffsetX=18,OffsetY=16,Width=740,Height=48,FontSize=17,Color="#C4D7EB"}
        ]});
        await SaveSceneGraphAsync(project with{ProjectFilePath=Path.Combine(stage,"Project.forgeproj")},scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(stage,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("GraphDecor3DInstructions")+"\n");
        return scene;
    }
}
