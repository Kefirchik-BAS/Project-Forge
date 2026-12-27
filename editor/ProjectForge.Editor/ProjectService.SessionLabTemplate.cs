using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Create an editable 2D round-trip example: visual graph command, trusted C# motion, graph/HUD result.</summary>
    private async Task BuildSessionLabAsync(ForgeProjectManifest project)
    {
        const string speedKey="Demo.Speed",angleKey="Demo.Angle";
        string L(string key)=>EditorLocalization.Get(key);
        var scene=await LoadMainSceneAsync(project);
        var rotor=new SceneDecorBehaviour("session_rotate",0,0,SpeedKey:speedKey,AngleKey:angleKey).Write(
            new SceneSpritePresentation(100,100,100,TintRgb:0x86F5C4).Write(
                ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
                {Id=Guid.NewGuid(),Name=L("SessionLabRotor")},new ForgeTransform2D(0,0,0,3.8,3.8)),
                "Assets/Sprites/crystal.png")));
        // No physics or selected player can take ownership of the same transform.
        scene=new ScenePlayer(null,ScenePlayer.DefaultSpeed).Write(SceneCamera.Default.Write(scene with
        {Name=L("TemplateSessionLab"),Entities=[rotor]}));
        HudText Text(string key,double x,double y,double width,double font,string color)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=HudAnchor.TopLeft,OffsetX=x,OffsetY=y,Width=width,Height=42,FontSize=font,Color=color};
        HudButton Button(string key,double x,string color)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=HudAnchor.BottomLeft,OffsetX=x,OffsetY=24,Width=190,Height=50,FontSize=21,Color="#FFFFFF",Background=color};
        var forward=Button("SessionLabClockwise",24,"#256E6A");
        var backward=Button("SessionLabCounterclockwise",224,"#805B2C");
        var stop=Button("SessionLabStop",424,"#456888");
        var reset=Button("SessionLabResetAngle",624,"#695B89");
        scene=SceneHud.Write(scene,new HudDocument {Version=1,Texts=[],Buttons=[forward,backward,stop,reset]});
        var graph=SceneGraphDraft.Create(scene.Name,[],sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),behaviourKinds:GraphBehaviourKinds(scene));
        var angle=graph.AddVariable("MeasuredAngle",0);
        var acknowledged=graph.AddVariable("AcknowledgedAngle",0);
        var effectiveSpeed=graph.AddVariable("EffectiveSpeed",0);
        Guid Node(string type,double x,double y,string text="",Guid? target=null,int value=0)
        {
            var id=graph.AddNode(type,x,y);
            if(type!=GraphNodeTypes.End)graph.SetProperties(id,text,target,value,
                sessionOperation:type==GraphNodeTypes.CommandSessionInt?"set":null);
            return id;
        }
        void Link(params Guid[] nodes)
        {for(int i=1;i<nodes.Length;i++)graph.Connect(nodes[i-1],"out",nodes[i]);}
        var start=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var message=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        graph.SetProperties(message,L("SessionLabHint"),null,0);
        var initial=Node(GraphNodeTypes.CommandSessionInt,280,40,speedKey,value:90);
        var initialAngle=Node(GraphNodeTypes.SendBehaviourInt,560,40,target:rotor.Id,value:0);
        graph.Move(message,840,40);
        graph.Move(graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id,1120,40);
        Link(start,initial,initialAngle,message);
        void Command(HudButton button,string key,int value,double y,bool viaCSharp=false)
        {
            var set=viaCSharp?Node(GraphNodeTypes.SendBehaviourInt,300,y+80,GraphNodeTypes.RotationSetSpeedSignal,rotor.Id,value):
                Node(GraphNodeTypes.CommandSessionInt,300,y+80,speedKey,value:value);
            Link(Node(GraphNodeTypes.KeyDown,20,y,key),set);
            Link(Node(GraphNodeTypes.UiClick,20,y+165,target:button.Id),set);
            Link(set,Node(GraphNodeTypes.End,580,y+80));
        }
        Command(forward,"1",90,280);Command(backward,"2",-90,630,viaCSharp:true);Command(stop,"3",0,980);
        var resetAngle=Node(GraphNodeTypes.SendBehaviourInt,300,1410,target:rotor.Id,value:0);
        Link(Node(GraphNodeTypes.KeyDown,20,1330,"4"),resetAngle);
        Link(Node(GraphNodeTypes.UiClick,20,1495,target:reset.Id),resetAngle);
        Link(resetAngle,Node(GraphNodeTypes.End,580,1410));
        var callback=graph.AddNode(GraphNodeTypes.BehaviourIntEvent,20,1900);
        graph.SetProperties(callback,GraphNodeTypes.RotationAngleSetEvent,rotor.Id,0,otherEntity:acknowledged);
        Link(callback,Node(GraphNodeTypes.End,300,1900));
        var speedCallback=graph.AddNode(GraphNodeTypes.BehaviourIntEvent,20,2120);
        graph.SetProperties(speedCallback,GraphNodeTypes.RotationSpeedChangedEvent,rotor.Id,0,otherEntity:effectiveSpeed);
        Link(speedCallback,Node(GraphNodeTypes.End,300,2120));
        var timer=Node(GraphNodeTypes.Timer,20,1680,value:1);
        Link(timer,Node(GraphNodeTypes.LoadSessionInt,300,1680,angleKey,angle),Node(GraphNodeTypes.End,580,1680));
        scene=SceneHud.Write(scene,new HudDocument {Version=1,Buttons=[forward,backward,stop,reset],Texts=[
            Text("TemplateSessionLab",24,16,650,28,"#85F4DB"),
            Text("SessionLabSpeed",24,68,580,23,"#FFD58D") with
                {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=speedKey}},
            Text("SessionLabAngle",24,112,580,23,"#86F5C4") with
                {Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=angle}},
            Text("SessionLabAcknowledged",24,156,580,23,"#B7A8F5") with
                {Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=acknowledged}},
            Text("SessionLabSpeedObserved",24,200,580,23,"#B7A8F5") with
                {Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=effectiveSpeed}},
            Text("SessionLabHint",24,24,890,19,"#F2F6FB") with {Anchor=HudAnchor.BottomLeft,OffsetY=88,Height=70}
        ]});
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,graph.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+scene.Name+"\n\n"+L("SessionLabHint")+"\n\n"+L("SessionLabInstructions")+"\n");
    }
}
