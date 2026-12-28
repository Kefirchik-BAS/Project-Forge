using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A complete one-room recovery puzzle composed exclusively of reusable no-code recipes.</summary>
    private async Task BuildRecoveryStationAsync(ForgeProjectManifest project)
    {
        const string energy="Station.Energy",power="Station.Power";
        string L(string key)=>EditorLocalization.Get(key);
        var scene=await LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string key,double x,double y=0,double sx=1,double sy=1)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=L(key)},new ForgeTransform2D(x,y,0,sx,sy));
        ForgeSceneEntity Sprite(string key,string asset,double x,double y,double scale,int tint=0xFFFFFF)=>(SceneSpritePresentation.Default with{TintRgb=tint}).Write(
            ForgeSceneSprite2D.Write(Object(key,x,y,scale,scale),"Assets/Sprites/"+asset+".png"));
        ForgeSceneEntity Zone(ForgeSceneEntity entity,int action=0,double width=52)=>
            SceneBox2D.Write(entity,new SceneBox2D(width,44,IsTrigger:true,TriggerAction:action));
        ForgeSceneEntity Wall(double x,double y,double sx,double sy)=>SceneBox2D.Write(Object("QuestLabWall",x,y,sx,sy),new SceneBox2D(64,36));
        var player=SceneBox2D.Write(Sprite("RecoveryPlayer","robot-01",-285,0,.8),new SceneBox2D(14,14));
        var charge=Zone(Sprite("RecoveryCharge","crystal",-170,0,1.3,0x68B8FF),width:58);
        var console=Zone(Sprite("RecoverySwitch","beacon",-20,0,1),width:56);
        var lamp=Sprite("RecoveryLamp","crystal",-20,-50,.65,0x78F5C9);
        var save=Zone(Object("RecoveryCheckpoint",105),6,width:46);
        var exit=Zone(Sprite("RecoveryExit","beacon",250,0,1,0x78F5C9),width:52);

        HudText Text(string key,int x,int y,int width,int height,int font,string color,HudAnchor anchor=HudAnchor.TopLeft)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=anchor,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=font,Color=color};
        HudText Count(string label,string key,int x,string color)=>Text(label,x,12,240,34,18,color,HudAnchor.BottomLeft) with
        {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var goal=Text("RecoveryInitial",16,36,760,26,20,"#FFE297");
        var button=new HudButton{Id=Guid.NewGuid(),Text=L("RecoveryToggle"),Anchor=HudAnchor.TopRight,OffsetX=16,OffsetY=12,
            Width=165,Height=44,FontSize=18,Color="#FFFFFF",Background="#397E6D"};
        var hud=new HudDocument{Version=1,Texts=[Text("TemplateRecoveryStation",16,8,550,28,20,"#A6E5FF"),goal,
            Text("RecoveryControls",16,64,920,24,18,"#D6E4F0"),Text("RecoveryLegend",16,90,920,23,17,"#BACADA"),
            Count("RecoveryEnergyCount",energy,16,"#A6E5FF"),Count("RecoveryPowerCount",power,270,"#A6E5B9")],Buttons=[button]};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,180).Write(new SceneCamera(player.Id,.75,
            new CameraProfile(0,-25,0,0,0,true,-336,-205,336,155)).Write(scene with{Name=L("TemplateRecoveryStation"),
            Entities=[Wall(0,-145,10,.3),Wall(0,145,10,.3),Wall(-320,0,.2,8),Wall(320,0,.2,8),player,charge,console,lamp,save,exit]})),hud),true);
        var graph=SceneGraphDraft.Create(scene.Name,GraphTriggers(scene),sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),
            hudElements:GraphHudElements(scene),hudTexts:GraphHudTexts(scene));
        graph.AttachProgressZone(scene,charge,new(energy,5,1,30,L("RecoveryChargeEnter"),L("RecoveryChargeComplete")));
        graph.AttachSharedSwitch(scene,console,new(power,L("RecoveryPowerOn"),L("RecoveryPowerOff"),"E",button.Id));
        graph.InsertStateIndicatorRecipe(scene,new(power,1,lamp.Id,true));
        var gate=graph.AttachCompositeGate(exit,new(energy,5,power,1,L("RecoveryBlocked"),ObjectiveGateAction.Win));
        var function=graph.InsertMissionHudRecipe(scene,new(energy,5,goal.Id,L("RecoveryInitial"),L("RecoveryInitial"),L("RecoveryReady")));
        // A charged station still needs power; extend the ordinary mission function with the
        // second comparison so the next action is always explicit (including after a reload).
        var first=graph.Document.Connections.Single(e=>e.FromNodeId==function&&e.FromPortId=="out").ToNodeId;
        var readyCaption=graph.Document.Connections.Single(e=>e.FromNodeId==first&&e.FromPortId=="true").ToNodeId;
        var result=graph.Document.Connections.Single(e=>e.FromNodeId==readyCaption&&e.FromPortId=="out").ToNodeId;
        var captionPosition=graph.Document.Nodes.Single(n=>n.Id==readyCaption).Position;
        var powerCheck=graph.AddNode(GraphNodeTypes.BranchSessionInt,captionPosition.X-280,captionPosition.Y);
        graph.SetProperties(powerCheck,power,null,1,sessionOperation:"ge");
        var fullyReady=graph.AddNode(GraphNodeTypes.SetHudText,captionPosition.X,captionPosition.Y-200);
        graph.SetProperties(fullyReady,L("RecoveryFullyReady"),goal.Id,0);
        graph.Connect(first,"true",powerCheck);graph.Connect(powerCheck,"false",readyCaption);
        graph.Connect(powerCheck,"true",fullyReady);graph.Connect(fullyReady,"out",result);
        // Keep victory visible after the terminal command stops the periodic presentation refresh.
        var entry=graph.Document.Connections.Single(e=>e.FromNodeId==gate&&e.FromPortId=="out").ToNodeId;
        var second=graph.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="true").ToNodeId;
        var success=graph.Document.Connections.Single(e=>e.FromNodeId==second&&e.FromPortId=="true").ToNodeId;
        var terminal=graph.Document.Connections.Single(e=>e.FromNodeId==success&&e.FromPortId=="out").ToNodeId;
        var position=graph.Document.Nodes.Single(n=>n.Id==success).Position;
        var victory=graph.AddNode(GraphNodeTypes.SetHudText,position.X+280,position.Y+140);
        graph.SetProperties(victory,L("RecoveryVictory"),goal.Id,0);
        graph.Connect(success,"out",victory);graph.Connect(victory,"out",terminal);
        var startMessage=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("GraphDefaultMessage"));
        graph.SetProperties(startMessage.Id,L("RecoveryInitial"),null,0);
        _=graph.Compile();
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,graph.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+L("TemplateRecoveryStation")+"\n\n"+L("RecoveryControls")+"\n\n"+L("RecoveryLegend")+"\n\n"+L("RecoveryInstructions")+"\n");
    }
}
