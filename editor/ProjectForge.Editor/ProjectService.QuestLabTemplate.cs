using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>A complete small quest made out of the same editable catalog recipes available to authors.</summary>
    private async Task BuildQuestLabAsync(ForgeProjectManifest project)
    {
        const string inventory="Quest.Samples",completed="Quest.Delivered",reward="Quest.Reward";
        string L(string key)=>EditorLocalization.Get(key);
        var scene=await LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string key,double x,double y=0,double sx=1,double sy=1)=>
            ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=L(key)},new ForgeTransform2D(x,y,0,sx,sy));
        ForgeSceneEntity Sprite(string key,string asset,double x,double scale=1)=>
            ForgeSceneSprite2D.Write(Object(key,x,0,scale,scale),"Assets/Sprites/"+asset+".png");
        ForgeSceneEntity Zone(ForgeSceneEntity entity,int action=0,double width=40,double height=44)=>
            SceneBox2D.Write(entity,new SceneBox2D(width,height,IsTrigger:true,TriggerAction:action));
        ForgeSceneEntity Wall(double x,double y,double sx,double sy)=>SceneBox2D.Write(Object("QuestLabWall",x,y,sx,sy),new SceneBox2D(64,36));
        var player=SceneBox2D.Write(Sprite("QuestLabPlayer","robot-01",-285,.8),new SceneBox2D(14,14));
        var items=new[]{-205d,-135d,-65d}.Select(x=>Zone(Sprite("QuestLabCrystal","crystal",x,.68))).ToArray();
        var before=Zone(Object("QuestLabBefore",10),6);
        var recipient=Zone(Sprite("QuestLabRecipient","beacon",95),width:50,height:52);
        var after=Zone(Object("QuestLabAfter",175),6);
        var finish=Zone(Object("QuestLabFinish",255),width:44,height:44);
        var hudTitle=new HudText {Id=Guid.NewGuid(),Text=L("TemplateQuestLab"),Anchor=HudAnchor.TopLeft,
            OffsetX=16,OffsetY=8,Width=550,Height=28,FontSize=20,Color="#A6E5FF"};
        HudText Text(string key,int x,int y,int width,int height,int font,string color,HudAnchor anchor=HudAnchor.TopLeft)=>new()
        {Id=Guid.NewGuid(),Text=L(key),Anchor=anchor,OffsetX=x,OffsetY=y,Width=width,Height=height,FontSize=font,Color=color};
        var objective=Text("QuestLabInitial",16,36,730,26,20,"#FFE297");
        var controls=Text("QuestLabControls",16,64,730,24,18,"#D6E4F0");
        var legend=Text("QuestLabLegend",16,90,920,23,17,"#BACADA");
        var count=Text("QuestLabInventory",16,12,240,34,18,"#A6E5FF",HudAnchor.BottomLeft) with
            {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=inventory}};
        var flag=Text("QuestLabDelivered",270,12,216,34,18,"#A6E5B9",HudAnchor.BottomLeft) with
            {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=completed}};
        var award=Text("QuestLabReward",16,12,175,34,18,"#FFE297",HudAnchor.BottomRight) with
            {Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=reward}};
        var button=new HudButton{Id=Guid.NewGuid(),Text=L("QuestLabDeliver"),Anchor=HudAnchor.TopRight,
            OffsetX=16,OffsetY=12,Width=165,Height=44,FontSize=18,Color="#FFFFFF",Background="#397E6D"};
        scene=SceneHud.Write(new ScenePlayer(player.Id,180).Write(new SceneCamera(player.Id,.75,
            new CameraProfile(0,-25,0,0,0,true,-336,-205,336,155)).Write(scene with
            {Name=L("TemplateQuestLab"),Entities=[Wall(0,-145,10,.3),Wall(0,145,10,.3),Wall(-320,0,.2,8),Wall(320,0,.2,8),
                player,..items,before,recipient,after,finish]})),new HudDocument{Version=1,Texts=[hudTitle,objective,controls,legend,count,flag,award],Buttons=[button]});
        var draft=SceneGraphDraft.Create(scene.Name,GraphTriggers(scene),sceneEntities:GraphEntities(scene),
            sceneButtons:GraphButtons(scene),hudElements:GraphHudElements(scene),hudTexts:GraphHudTexts(scene));
        // Use the exact same complete quest operation available in the no-code recipe picker.
        // Its uninterrupted Start restoration prefix keeps every pickup available for later group balancing.
        draft.InsertCollectionDelivery(scene,new(new(items.Select(item=>item.Id).ToArray(),new(inventory,1,L("QuestLabInventory"))),
            recipient.Id,new(inventory,3,completed,L("QuestLabSuccess"),"E",button.Id,QuestTurnInAction.Stay,RewardKey:reward,RewardAmount:3),
            new(completed,1,objective.Id,L("QuestLabInitial"),L("QuestLabReady"),L("QuestLabDone"),inventory,3)));
        draft.AttachObjectiveGate(finish,new(completed,1,L("QuestLabBlocked"),ObjectiveGateAction.Win));
        var function=draft.MissionHudEdits(scene).Single(h=>h.Target==objective.Id).Entry;
        if(draft.NotesEditable)draft.SetNodeNote(function,L("QuestLabHudNote"));
        var startMessage=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("GraphDefaultMessage")).Id;
        draft.SetProperties(startMessage,L("QuestLabInitial"),null,0);
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,draft.Document,null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md"),
            "# "+scene.Name+"\n\n"+L("QuestLabControls")+"\n\n"+L("QuestLabLegend")+"\n\n"+L("QuestLabInstructions")+"\n");
    }
}
