using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A two-scene expedition where a completed staged conversation grants access to the sample mission.</summary>
    private async Task BuildExpeditionPassAsync(ForgeProjectManifest project)
    {
        const string briefing="Expedition.Briefing",samples="Expedition.Samples";
        string L(string key)=>EditorLocalization.Get(key);
        var camp=await LoadMainSceneAsync(project);
        var lab=await CreateSceneAsync(project,L("ExpeditionLab"));
        ForgeSceneEntity Object(string key,double x,double y=0,double sx=1,double sy=1)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=L(key)},new ForgeTransform2D(x,y,0,sx,sy));
        ForgeSceneEntity Sprite(string key,string asset,double x,double scale=1,int tint=0xFFFFFF)=>(SceneSpritePresentation.Default with{TintRgb=tint}).Write(
            ForgeSceneSprite2D.Write(Object(key,x,0,scale,scale),"Assets/Sprites/"+asset+".png"));
        ForgeSceneEntity Zone(ForgeSceneEntity entity,int action=0,double width=52)=>
            SceneBox2D.Write(entity,new SceneBox2D(width,44,IsTrigger:true,TriggerAction:action));
        ForgeSceneEntity Wall(double x,double y,double sx,double sy)=>SceneBox2D.Write(Object("QuestLabWall",x,y,sx,sy),new SceneBox2D(64,36));
        ForgeSceneEntity[] Walls()=>[Wall(0,-145,10,.3),Wall(0,145,10,.3),Wall(-320,0,.2,8),Wall(320,0,.2,8)];
        ForgeSceneEntity Actor()=>SceneBox2D.Write(Sprite("ExpeditionPlayer","robot-01",-285,.8),new SceneBox2D(14,14));
        var player=Actor();var labPlayer=Actor();
        var guide=Zone(Sprite("ExpeditionGuide","robot-02",-175,1.25,0xA6E5FF),width:54);
        var campSave=Zone(Object("ExpeditionCheckpoint",-55),6,width:46);
        var portal=Zone(Sprite("ExpeditionPortal","beacon",240),width:54);
        var crystals=new[]{-165d,-55d}.Select(x=>Zone(Sprite("ExpeditionSample","crystal",x,1.15,0xD4B5FF),width:46)).ToArray();
        var labSave=Zone(Object("ExpeditionCheckpoint",75),6,width:46);
        var finish=Zone(Sprite("ExpeditionFinish","beacon",250,1,0x78F5C9),width:54);

        HudText Text(string key,int x,int y,int width,int height,int font,string color,HudAnchor anchor=HudAnchor.TopLeft)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=anchor,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=font,Color=color};
        HudText Count(string label,string key,int x,string color)=>Text(label,x,12,240,34,18,color,HudAnchor.BottomLeft) with
        {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var campGoal=Text("ExpeditionInitial",16,36,760,26,20,"#FFE297");
        var labGoal=Text("ExpeditionLabInitial",16,36,760,26,20,"#FFE297");
        var button=new HudButton{Id=Guid.NewGuid(),Text=L("ExpeditionTalk"),Anchor=HudAnchor.TopRight,OffsetX=16,OffsetY=12,
            Width=165,Height=44,FontSize=18,Color="#FFFFFF",Background="#397E6D"};
        HudDocument Hud(string title,HudText goal,string controls,string legend,HudButton[] buttons)=>new(){Version=1,
            Texts=[Text(title,16,8,550,28,20,"#A6E5FF"),goal,Text(controls,16,64,920,24,18,"#D6E4F0"),
                Text(legend,16,90,920,23,17,"#BACADA"),Count("ExpeditionDialogueCount",briefing,16,"#D4B5FF"),Count("ExpeditionSamplesCount",samples,270,"#A6E5FF")],Buttons=buttons};
        ForgeSceneManifest Room(ForgeSceneManifest scene,string name,ForgeSceneEntity actor,ForgeSceneEntity[] objects,HudDocument hud)=>
            SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(actor.Id,180).Write(new SceneCamera(actor.Id,.75,
                new CameraProfile(0,-25,0,0,0,true,-336,-205,336,155)).Write(scene with{Name=L(name),Entities=[..Walls(),actor,..objects]})),hud),true);
        camp=Room(camp,"ExpeditionCamp",player,[guide,campSave,portal],Hud("ExpeditionCamp",campGoal,"ExpeditionControls","ExpeditionCampLegend",[button]));
        lab=Room(lab,"ExpeditionLab",labPlayer,[..crystals,labSave,finish],Hud("ExpeditionLab",labGoal,"ExpeditionLabControls","ExpeditionLabLegend",[]));
        SceneGraphDraft Draft(ForgeSceneManifest scene,HashSet<Guid> targets)=>SceneGraphDraft.Create(scene.Name,GraphTriggers(scene),
            sceneTargets:targets,sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),hudElements:GraphHudElements(scene),hudTexts:GraphHudTexts(scene));
        var campGraph=Draft(camp,[lab.SceneId]);
        campGraph.AttachStagedConversation(camp,guide,new(briefing,[L("ExpeditionLine1"),L("ExpeditionLine2"),L("ExpeditionLine3")],L("ExpeditionRevisit"),"E",button.Id));
        campGraph.AttachObjectiveGate(portal,new(briefing,3,L("ExpeditionBlocked"),ObjectiveGateAction.ChangeScene,lab.SceneId));
        campGraph.InsertMissionHudRecipe(camp,new(briefing,3,campGoal.Id,L("ExpeditionInitial"),L("ExpeditionProgress"),L("ExpeditionReady")));
        var labGraph=Draft(lab,[]);
        foreach(var sample in crystals)labGraph.AttachPersistentCollectible(sample,new(samples,1,L("ExpeditionSamplesCount")));
        var gate=labGraph.AttachObjectiveGate(finish,new(samples,2,L("ExpeditionFinishBlocked"),ObjectiveGateAction.Win));
        labGraph.InsertMissionHudRecipe(lab,new(samples,2,labGoal.Id,L("ExpeditionLabInitial"),L("ExpeditionLabProgress"),L("ExpeditionLabReady")));
        // Finish updates the objective before the terminal command stops the periodic caption refresh.
        var condition=labGraph.Document.Connections.Single(e=>e.FromNodeId==gate&&e.FromPortId=="out").ToNodeId;
        var success=labGraph.Document.Connections.Single(e=>e.FromNodeId==condition&&e.FromPortId=="true").ToNodeId;
        var terminal=labGraph.Document.Connections.Single(e=>e.FromNodeId==success&&e.FromPortId=="out").ToNodeId;
        var position=labGraph.Document.Nodes.Single(n=>n.Id==success).Position;
        var victory=labGraph.AddNode(GraphNodeTypes.SetHudText,position.X+280,position.Y+140);
        labGraph.SetProperties(victory,L("ExpeditionVictory"),labGoal.Id,0);
        labGraph.Connect(success,"out",victory);labGraph.Connect(victory,"out",terminal);
        void StartMessage(SceneGraphDraft draft,string label)
        {
            var node=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("GraphDefaultMessage"));
            draft.SetProperties(node.Id,L(label),null,0);_=draft.Compile();
        }
        StartMessage(campGraph,"ExpeditionInitial");StartMessage(labGraph,"ExpeditionLabInitial");
        await SaveSceneAsync(project,camp);await SaveSceneAsync(project,lab);
        await SaveSceneGraphAsync(project,camp,campGraph.Document,null);await SaveSceneGraphAsync(project,lab,labGraph.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+L("TemplateExpeditionPass")+"\n\n"+L("ExpeditionControls")+"\n\n"+L("ExpeditionCampLegend")+"\n\n"+L("ExpeditionLabLegend")+"\n\n"+L("ExpeditionInstructions")+"\n");
    }
}
