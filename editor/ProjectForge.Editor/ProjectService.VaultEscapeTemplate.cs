using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A two-room playable escape: recover the core behind reusable key access and return to an explicit exit.</summary>
    private async Task BuildVaultEscapeAsync(ForgeProjectManifest project)
    {
        const string keys="Vault.Keys",core="Vault.Core";
        string L(string key)=>EditorLocalization.Get(key);
        var camp=await LoadMainSceneAsync(project);
        var vault=await CreateSceneAsync(project,L("VaultEscapeVault"));
        ForgeSceneEntity Object(string key,double x,double y=0,double sx=1,double sy=1)=>ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=L(key)},new ForgeTransform2D(x,y,0,sx,sy));
        ForgeSceneEntity Sprite(string key,string asset,double x,double scale=1,int tint=0xFFFFFF)=>(SceneSpritePresentation.Default with{TintRgb=tint}).Write(
            ForgeSceneSprite2D.Write(Object(key,x,0,scale,scale),"Assets/Sprites/"+asset+".png"));
        ForgeSceneEntity Zone(ForgeSceneEntity entity,int action=0,Guid? target=null,double width=40)=>
            SceneBox2D.Write(entity,new SceneBox2D(width,44,IsTrigger:true,TriggerAction:action,TargetScene:target));
        ForgeSceneEntity Wall(double x,double y,double sx,double sy)=>SceneBox2D.Write(Object("QuestLabWall",x,y,sx,sy),new SceneBox2D(64,36));
        ForgeSceneEntity[] Walls()=>[Wall(0,-145,10,.3),Wall(0,145,10,.3),Wall(-320,0,.2,8),Wall(320,0,.2,8)];
        ForgeSceneEntity Actor(string asset)=>SceneBox2D.Write(Sprite("VaultEscapePlayer",asset,-285,.8),new SceneBox2D(14,14));
        var player=Actor("robot-01");var vaultPlayer=Actor("robot-01");
        var crystals=new[]{-205d,-135d}.Select(x=>Zone(Sprite("VaultEscapeKey","crystal",x,.68))).ToArray();
        var campSave=Zone(Object("VaultEscapeCheckpoint",-50),6,width:46);
        var gate=Zone(Sprite("VaultEscapeGate","beacon",70),width:54);
        var exit=Zone(Object("VaultEscapeExit",255),width:44);
        var artifact=Zone(Sprite("VaultEscapeCore","crystal",-40,1.3,0x68B8FF),width:52);
        var vaultSave=Zone(Object("VaultEscapeCheckpoint",80),6,width:46);
        var back=Zone(Sprite("VaultEscapeReturn","beacon",250,1,0x78F5C9),7,camp.SceneId,width:52);
        HudText Text(string key,int x,int y,int width,int height,int font,string color,HudAnchor anchor=HudAnchor.TopLeft)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=anchor,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=font,Color=color};
        HudText Count(string label,string key,int x,string color)=>Text(label,x,12,240,34,18,color,HudAnchor.BottomLeft) with
        {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var campGoal=Text("VaultEscapeStart",16,36,760,26,20,"#FFE297");
        var vaultGoal=Text("VaultEscapeFind",16,36,760,26,20,"#FFE297");
        var button=new HudButton{Id=Guid.NewGuid(),Text=L("VaultEscapeButton"),Anchor=HudAnchor.TopRight,OffsetX=16,OffsetY=12,
            Width=165,Height=44,FontSize=18,Color="#FFFFFF",Background="#397E6D"};
        HudDocument Hud(string title,HudText goal,string legend,HudButton[] buttons)=>new(){Version=1,
            Texts=[Text(title,16,8,550,28,20,"#A6E5FF"),goal,Text("VaultEscapeControls",16,64,920,24,18,"#D6E4F0"),
                Text(legend,16,90,920,23,17,"#BACADA"),Count("VaultEscapeKeys",keys,16,"#D4B5FF"),Count("VaultEscapeCoreCount",core,270,"#A6E5FF")],Buttons=buttons};
        ForgeSceneManifest Room(ForgeSceneManifest scene,string name,ForgeSceneEntity actor,ForgeSceneEntity[] objects,HudDocument hud)=>
            SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(actor.Id,180).Write(new SceneCamera(actor.Id,.75,
                new CameraProfile(0,-25,0,0,0,true,-336,-205,336,155)).Write(scene with{Name=L(name),Entities=[..Walls(),actor,..objects]})),hud),true);
        camp=Room(camp,"VaultEscapeCamp",player,[..crystals,campSave,gate,exit],Hud("VaultEscapeCamp",campGoal,"VaultEscapeLegendCamp",[button]));
        vault=Room(vault,"VaultEscapeVault",vaultPlayer,[artifact,vaultSave,back],Hud("VaultEscapeVault",vaultGoal,"VaultEscapeLegendVault",[]));
        SceneGraphDraft Draft(ForgeSceneManifest scene,Guid target)=>SceneGraphDraft.Create(scene.Name,GraphTriggers(scene),
            sceneTargets:new HashSet<Guid>{target},sceneEntities:GraphEntities(scene),sceneButtons:GraphButtons(scene),hudElements:GraphHudElements(scene),hudTexts:GraphHudTexts(scene));
        var campGraph=Draft(camp,vault.SceneId);
        campGraph.AttachLockedPortal(camp,gate,new(keys,2,L("VaultEscapeBlocked"),"E",button.Id,vault.SceneId));
        var exitEntry=campGraph.AttachObjectiveGate(exit,new(core,1,L("VaultEscapeExitBlocked"),ObjectiveGateAction.Win));
        // The acquired core takes precedence over key readiness when returning to the station.
        var function=campGraph.InsertMissionHudRecipe(camp,new(core,1,campGoal.Id,L("VaultEscapeStart"),L("VaultEscapeReady"),L("VaultEscapeDone")));
        var coreCheck=campGraph.Document.Connections.Single(e=>e.FromNodeId==function&&e.FromPortId=="out").ToNodeId;
        var keysCheck=campGraph.Document.Connections.Single(e=>e.FromNodeId==coreCheck&&e.FromPortId=="false").ToNodeId;
        campGraph.SetProperties(keysCheck,keys,null,2,sessionOperation:"ge");
        foreach(var item in crystals)campGraph.AttachPersistentCollectible(item,new(keys,1,L("VaultEscapeKeys")));
        // Finish updates the visible objective before the terminal command stops the periodic timer.
        var exitCheck=campGraph.Document.Connections.Single(e=>e.FromNodeId==exitEntry&&e.FromPortId=="out").ToNodeId;
        var exitSuccess=campGraph.Document.Connections.Single(e=>e.FromNodeId==exitCheck&&e.FromPortId=="true").ToNodeId;
        var win=campGraph.Document.Connections.Single(e=>e.FromNodeId==exitSuccess&&e.FromPortId=="out").ToNodeId;
        var position=campGraph.Document.Nodes.Single(n=>n.Id==exitSuccess).Position;
        var victory=campGraph.AddNode(GraphNodeTypes.SetHudText,position.X+280,position.Y+140);
        campGraph.SetProperties(victory,L("VaultEscapeVictory"),campGoal.Id,0);
        campGraph.Connect(exitSuccess,"out",victory);campGraph.Connect(victory,"out",win);
        var vaultGraph=Draft(vault,camp.SceneId);
        vaultGraph.InsertMissionHudRecipe(vault,new(core,1,vaultGoal.Id,L("VaultEscapeFind"),L("VaultEscapeFind"),L("VaultEscapeBack")));
        vaultGraph.AttachPersistentCollectible(artifact,new(core,1,L("VaultEscapeCoreCount")));
        void StartMessage(SceneGraphDraft draft,string label)
        {
            var node=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("GraphDefaultMessage"));
            draft.SetProperties(node.Id,L(label),null,0);
        }
        StartMessage(campGraph,"VaultEscapeCamp");StartMessage(vaultGraph,"VaultEscapeVault");
        await SaveSceneAsync(project,camp);await SaveSceneAsync(project,vault);
        await SaveSceneGraphAsync(project,camp,campGraph.Document,null);await SaveSceneGraphAsync(project,vault,vaultGraph.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+L("TemplateVaultEscape")+"\n\n"+L("VaultEscapeControls")+"\n\n"+L("VaultEscapeLegendCamp")+"\n\n"+L("VaultEscapeLegendVault")+"\n\n"+L("VaultEscapeInstructions")+"\n");
    }
}
