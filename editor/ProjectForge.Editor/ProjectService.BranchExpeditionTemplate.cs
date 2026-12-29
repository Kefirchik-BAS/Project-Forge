using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A complete three-scene adventure with a persistent dialogue choice and two different playable endings.</summary>
    private async Task BuildBranchExpeditionAsync(ForgeProjectManifest project)
    {
        const string choice="Route.Choice",samples="Route.Crystals",power="Route.Power",relay="Route.Relay";
        string L(string key)=>EditorLocalization.Get(key);
        var camp=await LoadMainSceneAsync(project);var garden=await CreateSceneAsync(project,L("BranchExpeditionGarden"));var tower=await CreateSceneAsync(project,L("BranchExpeditionTower"));
        ForgeSceneEntity Object(string key,double x,double y=0,double sx=1,double sy=1)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=L(key)},new ForgeTransform2D(x,y,0,sx,sy));
        ForgeSceneEntity Sprite(string key,string asset,double x,double scale=1,int tint=0xFFFFFF)=>(SceneSpritePresentation.Default with{TintRgb=tint}).Write(
            ForgeSceneSprite2D.Write(Object(key,x,0,scale,scale),"Assets/Sprites/"+asset+".png"));
        ForgeSceneEntity Zone(ForgeSceneEntity entity,int action=0,double width=52)=>SceneBox2D.Write(entity,new SceneBox2D(width,44,IsTrigger:true,TriggerAction:action));
        ForgeSceneEntity Wall(double x,double y,double sx,double sy)=>SceneBox2D.Write(Object("QuestLabWall",x,y,sx,sy),new SceneBox2D(64,36));
        ForgeSceneEntity[] Walls()=>[Wall(0,-145,10,.3),Wall(0,145,10,.3),Wall(-320,0,.2,8),Wall(320,0,.2,8)];
        ForgeSceneEntity Actor()=>(SceneSpritePresentation.Default with{RenderLayer=1}).Write(SceneBox2D.Write(Sprite("ExpeditionPlayer","robot-01",-285,.8),new SceneBox2D(14,14)));
        var player=Actor();var gardenPlayer=Actor();var towerPlayer=Actor();
        var guide=Zone(Sprite("ExpeditionGuide","robot-02",-175,1.3,0xA6E5FF),width:70);
        var campSave=Zone(Object("ExpeditionCheckpoint",-35),6,width:46);
        var portal=Zone(Sprite("BranchExpeditionPortal","beacon",240),width:54);
        var crystals=new[]{-165d,-55d}.Select(x=>Zone(Sprite("ExpeditionSample","crystal",x,1.15,0x86F5C4),width:46)).ToArray();
        var gardenSave=Zone(Object("ExpeditionCheckpoint",75),6,width:46);
        var gardenFinish=Zone(Sprite("ExpeditionFinish","beacon",250,1,0x78F5C9),width:54);
        var console=Zone(Sprite("BranchExpeditionConsole","beacon",-165,1.15,0xFFD58D),width:70);
        var lamp=ForgeSceneTransform2D.Write(Sprite("BranchExpeditionLamp","crystal",-165,.65,0xA6E5FF),new ForgeTransform2D(-165,-50,0,.65,.65));
        var relayConsole=Zone(Sprite("BranchExpeditionRelayConsole","beacon",-25,1.15,0xA6E5FF),width:70);
        var relayLamp=ForgeSceneTransform2D.Write(Sprite("BranchExpeditionRelayLamp","crystal",-25,.65,0x86F5C4),new ForgeTransform2D(-25,-50,0,.65,.65));
        var towerSave=Zone(Object("ExpeditionCheckpoint",75),6,width:46);
        var towerFinish=Zone(Sprite("ExpeditionFinish","beacon",250,1,0xD4B5FF),width:54);
        HudText Text(string key,int x,int y,int width,int height,int font,string color,HudAnchor anchor=HudAnchor.TopLeft)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=anchor,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=font,Color=color};
        HudText Count(string label,string key,int x,string color)=>Text(label,x,12,250,34,18,color,HudAnchor.BottomLeft) with
        {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        HudButton Button(string name,int x,int width,string background)=>new(){Id=Guid.NewGuid(),Text=L(name),Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=12,Width=width,Height=36,FontSize=17,Color="#FFFFFF",Background=background};
        var gardenButton=Button("BranchExpeditionGardenButton",170,145,"#256E6A");var towerButton=Button("BranchExpeditionTowerButton",16,145,"#805B2C");
        var powerButton=Button("BranchExpeditionPowerButton",170,145,"#456888");
        var relayButton=Button("BranchExpeditionRelayButton",16,145,"#256E6A");
        var campGoal=Text("BranchExpeditionInitial",16,51,925,27,19,"#FFE297");
        var gardenGoal=Text("BranchExpeditionGardenInitial",16,51,925,27,19,"#FFE297");
        var towerGoal=Text("BranchExpeditionTowerInitial",16,51,925,27,19,"#FFE297");
        HudDocument Hud(string title,HudText goal,string controls,string legend,HudButton[] buttons,params HudText[] progress)=>new(){Version=1,
            Texts=[Text(title,16,8,425,28,20,"#A6E5FF"),goal,Text(controls,16,80,925,22,17,"#D6E4F0"),
                Text(legend,16,104,925,22,16,"#BACADA"),Count("BranchExpeditionChoiceCount",choice,16,"#D4B5FF"),..progress],Buttons=buttons};
        ForgeSceneManifest Room(ForgeSceneManifest scene,string name,ForgeSceneEntity actor,ForgeSceneEntity[] objects,HudDocument hud)=>
            SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(actor.Id,180).Write(new SceneCamera(actor.Id,.75,
                new CameraProfile(0,-25,0,0,0,true,-336,-205,336,155)).Write(scene with{Name=L(name),Entities=[..Walls(),actor,..objects]})),hud),true);
        camp=Room(camp,"BranchExpeditionCamp",player,[guide,campSave,portal],Hud("BranchExpeditionCamp",campGoal,"BranchExpeditionControls","BranchExpeditionCampLegend",[gardenButton,towerButton]));
        garden=Room(garden,"BranchExpeditionGarden",gardenPlayer,[..crystals,gardenSave,gardenFinish],Hud("BranchExpeditionGarden",gardenGoal,"BranchExpeditionWalkControls","BranchExpeditionGardenLegend",[],Count("ExpeditionSamplesCount",samples,280,"#A6E5FF")));
        tower=Room(tower,"BranchExpeditionTower",towerPlayer,[console,lamp,relayConsole,relayLamp,towerSave,towerFinish],Hud("BranchExpeditionTower",towerGoal,"BranchExpeditionTowerControls","BranchExpeditionTowerLegend",[powerButton,relayButton],
            Count("BranchExpeditionPowerCount",power,280,"#A6E5FF"),Count("BranchExpeditionRelayCount",relay,544,"#A6E5B9")));
        camp=new SceneGameBriefing(L("BranchExpeditionBriefObjective"),L("BranchExpeditionBriefCamp")).Write(camp);
        garden=new SceneGameEnding(L("BranchExpeditionGardenVictory")).Write(new SceneGameBriefing(L("BranchExpeditionBriefObjective"),L("BranchExpeditionBriefGarden")).Write(garden));
        tower=new SceneGameEnding(L("BranchExpeditionTowerVictory")).Write(new SceneGameBriefing(L("BranchExpeditionBriefObjective"),L("BranchExpeditionBriefTower")).Write(tower));
        SceneGraphDraft Draft(ForgeSceneManifest scene,HashSet<Guid> targets)=>SceneGraphDraft.Create(scene.Name,GraphTriggers(scene),
            sceneTargets:targets,sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),hudElements:GraphHudElements(scene),hudTexts:GraphHudTexts(scene));
        var campGraph=Draft(camp,[garden.SceneId,tower.SceneId]);
        campGraph.AttachBranchConversation(camp,guide,new(choice,L("BranchExpeditionPrompt"),L("BranchExpeditionGardenChoice"),L("BranchExpeditionTowerChoice"),"1",gardenButton.Id,"2",towerButton.Id));
        campGraph.AttachChoicePortal(portal,new(choice,garden.SceneId,tower.SceneId,L("ScriptChoicePortalBlocked")));
        campGraph.InsertMissionHudRecipe(camp,new(choice,1,campGoal.Id,L("BranchExpeditionInitial"),L("BranchExpeditionInitial"),L("BranchExpeditionReady")));
        var gardenGraph=Draft(garden,[]);
        gardenGraph.InsertMissionHudRecipe(garden,new(samples,2,gardenGoal.Id,L("BranchExpeditionGardenInitial"),L("BranchExpeditionGardenProgress"),L("BranchExpeditionGardenReady")));
        foreach(var crystal in crystals)gardenGraph.AttachPersistentCollectible(crystal,new(samples,1,L("ExpeditionSamplesCount")));
        Finish(gardenGraph,gardenFinish,samples,2,gardenGoal,L("BranchExpeditionGardenVictory"));
        var towerGraph=Draft(tower,[]);
        towerGraph.AttachSharedSwitch(tower,console,new(power,L("BranchExpeditionPowerOn"),L("BranchExpeditionPowerOff"),"E",powerButton.Id));
        towerGraph.AttachSharedSwitch(tower,relayConsole,new(relay,L("BranchExpeditionRelayOn"),L("BranchExpeditionRelayOff"),"Q",relayButton.Id));
        towerGraph.InsertStateIndicatorRecipe(tower,new(power,1,lamp.Id,true));
        towerGraph.InsertStateIndicatorRecipe(tower,new(relay,1,relayLamp.Id,true));
        var function=towerGraph.InsertMissionHudRecipe(tower,new(power,1,towerGoal.Id,L("BranchExpeditionTowerInitial"),L("BranchExpeditionTowerInitial"),L("BranchExpeditionTowerPartial")));
        // The first powered line is not enough: inspect the second before the ready caption.
        var firstCheck=towerGraph.Document.Connections.Single(e=>e.FromNodeId==function&&e.FromPortId=="out").ToNodeId;
        var partial=towerGraph.Document.Connections.Single(e=>e.FromNodeId==firstCheck&&e.FromPortId=="true").ToNodeId;
        var result=towerGraph.Document.Connections.Single(e=>e.FromNodeId==partial&&e.FromPortId=="out").ToNodeId;
        var relayPosition=towerGraph.Document.Nodes.Single(n=>n.Id==partial).Position;
        var relayCheck=towerGraph.AddNode(GraphNodeTypes.BranchSessionInt,relayPosition.X-280,relayPosition.Y);
        towerGraph.SetProperties(relayCheck,relay,null,1,sessionOperation:"ge");
        var ready=towerGraph.AddNode(GraphNodeTypes.SetHudText,relayPosition.X,relayPosition.Y-200);
        towerGraph.SetProperties(ready,L("BranchExpeditionTowerReady"),towerGoal.Id,0);
        towerGraph.Connect(firstCheck,"true",relayCheck);towerGraph.Connect(relayCheck,"false",partial);
        towerGraph.Connect(relayCheck,"true",ready);towerGraph.Connect(ready,"out",result);
        Finish(towerGraph,towerFinish,power,1,towerGoal,L("BranchExpeditionTowerVictory"),relay);
        void Finish(SceneGraphDraft draft,ForgeSceneEntity entity,string key,int limit,HudText goal,string caption,string? secondKey=null)
        {
            var gate=secondKey is null?draft.AttachObjectiveGate(entity,new(key,limit,L("BranchExpeditionBlocked"),ObjectiveGateAction.Win)):
                draft.AttachCompositeGate(entity,new(key,limit,secondKey,1,L("BranchExpeditionBlocked"),ObjectiveGateAction.Win));
            var check=draft.Document.Connections.Single(e=>e.FromNodeId==gate&&e.FromPortId=="out").ToNodeId;
            var success=draft.Document.Connections.Single(e=>e.FromNodeId==check&&e.FromPortId=="true").ToNodeId;
            if(secondKey is not null)success=draft.Document.Connections.Single(e=>e.FromNodeId==success&&e.FromPortId=="true").ToNodeId;
            var terminal=draft.Document.Connections.Single(e=>e.FromNodeId==success&&e.FromPortId=="out").ToNodeId;
            var position=draft.Document.Nodes.Single(n=>n.Id==success).Position;
            var victory=draft.AddNode(GraphNodeTypes.SetHudText,position.X+280,position.Y+140);
            draft.SetProperties(victory,caption,goal.Id,0);draft.Connect(success,"out",victory);draft.Connect(victory,"out",terminal);
        }
        void StartMessage(SceneGraphDraft draft,string label)
        {
            var node=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("GraphDefaultMessage"));
            draft.SetProperties(node.Id,L(label),null,0);_=draft.Compile();
        }
        StartMessage(campGraph,"BranchExpeditionInitial");StartMessage(gardenGraph,"BranchExpeditionGardenInitial");StartMessage(towerGraph,"BranchExpeditionTowerInitial");
        await SaveSceneAsync(project,camp);await SaveSceneAsync(project,garden);await SaveSceneAsync(project,tower);
        await SaveSceneGraphAsync(project,camp,campGraph.Document,null);await SaveSceneGraphAsync(project,garden,gardenGraph.Document,null);await SaveSceneGraphAsync(project,tower,towerGraph.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),"# "+L("TemplateBranchExpedition")+"\n\n"+L("BranchExpeditionInstructions")+"\n");
    }
}
