using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A timed route made entirely from editable countdown, gate, indicator and mission HUD recipes.</summary>
    private async Task BuildTimedRelayAsync(ForgeProjectManifest project)
    {
        const string remaining="Relay.Seconds";
        string L(string key)=>EditorLocalization.Get(key);
        var scene=await LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string key,double x,double y=0,double sx=1,double sy=1)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=L(key)},new ForgeTransform2D(x,y,0,sx,sy));
        ForgeSceneEntity Sprite(string key,string asset,double x,double y,double scale,int tint=0xFFFFFF)=>(SceneSpritePresentation.Default with{TintRgb=tint}).Write(
            ForgeSceneSprite2D.Write(Object(key,x,y,scale,scale),"Assets/Sprites/"+asset+".png"));
        ForgeSceneEntity Zone(ForgeSceneEntity entity,int action=0,double width=52,double height=44)=>
            SceneBox2D.Write(entity,new SceneBox2D(width,height,IsTrigger:true,TriggerAction:action));
        ForgeSceneEntity Wall(double x,double y,double sx,double sy)=>SceneBox2D.Write(Object("QuestLabWall",x,y,sx,sy),new SceneBox2D(64,36));
        var player=SceneBox2D.Write(Sprite("RelayPlayer","robot-01",-285,0,.8),new SceneBox2D(14,14));
        var console=Zone(Sprite("RelayConsole","beacon",-210,0,1),width:56);
        var save=Zone(Object("RelayCheckpoint",-130),6,width:46);
        var passage=Zone(Object("RelayPassage",-130,-85),width:100,height:20);
        var finish=Zone(Sprite("RelayFinish","beacon",250,-85,1,0x78F5C9),width:54,height:54);
        var lamp=Sprite("RelayLamp","beacon",250,-25,.5,0x78F5C9);

        HudText Text(string key,int x,int y,int width,int height,int font,string color,HudAnchor anchor=HudAnchor.TopLeft)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=anchor,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=font,Color=color};
        var goal=Text("RelayInitial",16,36,760,26,20,"#FFE297");
        var count=Text("RelayCount",16,12,240,34,20,"#A6E5FF",HudAnchor.BottomLeft) with
        {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=remaining}};
        var button=new HudButton{Id=Guid.NewGuid(),Text=L("RelayButton"),Anchor=HudAnchor.TopRight,OffsetX=16,OffsetY=12,
            Width=165,Height=44,FontSize=18,Color="#FFFFFF",Background="#397E6D"};
        var hud=new HudDocument{Version=1,Texts=[Text("TemplateTimedRelay",16,8,550,28,20,"#A6E5FF"),goal,
            Text("RelayControls",16,64,920,24,18,"#D6E4F0"),Text("RelayLegend",16,90,920,23,17,"#BACADA"),count],Buttons=[button]};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,180).Write(new SceneCamera(player.Id,.75,
            new CameraProfile(0,-25,0,0,0,true,-336,-205,336,155)).Write(scene with{Name=L("TemplateTimedRelay"),
            Entities=[Wall(0,-145,10,.3),Wall(0,145,10,.3),Wall(-320,0,.2,8),Wall(320,0,.2,8),
                Wall(0,45,.3,5),player,console,save,passage,finish,lamp]})),hud),true);
        var graph=SceneGraphDraft.Create(scene.Name,GraphTriggers(scene),sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),
            hudElements:GraphHudElements(scene),hudTexts:GraphHudTexts(scene));
        graph.AttachTimedActivation(scene,console,new(remaining,6,L("RelayStart"),L("RelayExpired"),"E",button.Id));
        graph.InsertStateIndicatorRecipe(scene,new(remaining,1,lamp.Id,true));
        var gate=graph.AttachObjectiveGate(finish,new(remaining,1,L("RelayBlocked"),ObjectiveGateAction.Win));
        graph.InsertMissionHudRecipe(scene,new(remaining,1,goal.Id,L("RelayInitial"),L("RelayInitial"),L("RelayActive")));
        // The small nonterminal waypoint gives the novice the next direction without special runtime logic.
        double y=graph.Document.Nodes.Max(n=>n.Position.Y)+360;
        var upper=graph.AddNode(GraphNodeTypes.TriggerEnter,40,y);graph.SetProperties(upper,"",passage.Id,0);
        var hint=graph.AddNode(GraphNodeTypes.Message,320,y);graph.SetProperties(hint,L("RelayUpperHint"),null,0);
        var done=graph.AddNode(GraphNodeTypes.End,600,y);graph.Connect(upper,"out",hint);graph.Connect(hint,"out",done);
        // Keep victory visible after the terminal command stops the periodic caption refresh.
        var condition=graph.Document.Connections.Single(e=>e.FromNodeId==gate&&e.FromPortId=="out").ToNodeId;
        var success=graph.Document.Connections.Single(e=>e.FromNodeId==condition&&e.FromPortId=="true").ToNodeId;
        var terminal=graph.Document.Connections.Single(e=>e.FromNodeId==success&&e.FromPortId=="out").ToNodeId;
        var position=graph.Document.Nodes.Single(n=>n.Id==success).Position;
        var victory=graph.AddNode(GraphNodeTypes.SetHudText,position.X+280,position.Y+140);
        graph.SetProperties(victory,L("RelayVictory"),goal.Id,0);
        graph.Connect(success,"out",victory);graph.Connect(victory,"out",terminal);
        var initial=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("GraphDefaultMessage"));
        graph.SetProperties(initial.Id,L("RelayInitial"),null,0);
        _=graph.Compile();
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,graph.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+L("TemplateTimedRelay")+"\n\n"+L("RelayControls")+"\n\n"+L("RelayLegend")+"\n\n"+L("RelayInstructions")+"\n");
    }
}
