using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Use the actual native world and authored solid TileMap navigation, not a game demo.</summary>
    private async Task VerifyEncounterNavigationAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"NPC tile navigation");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string tile="Assets/Sprites/nav-wall.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,tile));
        var player=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player",Enabled=true},
            new ForgeTransform2D(64,0,0,1,1)),new SceneBox2D(4,4));
        var settings=new SceneDecorBehaviour("encounter",60,64,ApproachSpeed:160,DetectionRadius:260,StopDistance:16,StateKey:"Npc.State",NavigateTiles:true);
        var npc=settings.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="NPC",Enabled=true},
            new ForgeTransform2D(-64,0,12,1.5,1)));
        var map=new SceneTileMap(32,Enumerable.Range(-3,7).Where(y=>y!=1).Select(y=>new TileCell(0,y,tile,true,2)));
        scene=map.Write(new ScenePlayer(player.Id,180).Write(scene with{Entities=[player,npc]}));
        await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        npc=scene.Entities.Single(e=>e.Id==npc.Id);
        if(SceneDecorBehaviour.Read(npc)!=settings||npc.Components.Single(c=>c.TypeId==SceneDecorBehaviour.TypeId).SchemaVersion!=9)
            throw new Exception("Opt-in tile navigation did not persist.");
        // The real inspector opens the saved option and changing it uses ordinary authoring history.
        await ShowProjectAsync(project);RefreshHierarchy(npc.Id);
        if(DecorEncounterNavigation.IsChecked!=true)throw new Exception("Navigation option not restored in inspector.");
        var routed=settings with{Route="64,0;64,32",RoutePingPong=true};
        var routedReload=System.Text.Json.JsonSerializer.Deserialize<ForgeSceneEntity>(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(routed.Write(npc)))!;
        if(SceneDecorBehaviour.Read(routedReload)!=routed)throw new Exception("Tile routing with custom patrol path did not persist.");
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,180,"WASD",tileMap:map))
        {
            world.SetPaused(true);world.SetPreviewFocus(true);
            ForgeTransform2D Pose(Guid id)=>world.CaptureSnapshot().Single(e=>e.Id==id).Transform;
            bool detoured=false;
            void Tick()
            {
                world.Step();var p=Pose(npc.Id);
                if(map.IsSolidCell((int)Math.Floor(p.PositionX/32+.5),(int)Math.Floor(p.PositionY/32+.5))||
                    p.RotationDegrees!=12||p.ScaleX!=1.5||p.ScaleY!=1)throw new Exception("NPC crossed solid tile or changed authored pose properties.");
                if(Math.Abs(p.PositionY)>20)detoured=true;
            }
            double Separation(){var a=Pose(player.Id);var b=Pose(npc.Id);return Math.Sqrt(Math.Pow(a.PositionX-b.PositionX,2)+Math.Pow(a.PositionY-b.PositionY,2));}
            for(int i=0;i<240;i++)Tick();
            if(!detoured||Separation()>16.01||world.SessionState.Read("Npc.State")!=1)throw new Exception("NPC did not find actual gap and approach.");
            world.SetMovementKey(3,true);for(int i=0;i<45;i++)Tick();world.SetMovementKey(3,false);
            var movedPlayer=Pose(player.Id);if(movedPlayer.PositionX<90)throw new Exception("Player did not move for nav test.");
            for(int i=0;i<150;i++)Tick();
            if(Separation()>16.01)throw new Exception("NPC did not replan moving target.");
            world.SetMovementKey(3,true);for(int i=0;i<240;i++)Tick();world.SetMovementKey(3,false);
            bool returned=false;
            for(int i=0;i<480&&!returned;i++){Tick();var p=Pose(npc.Id);returned=world.SessionState.Read("Npc.State")==0&&Math.Abs(p.PositionX+64)<.01&&Math.Abs(p.PositionY)<.01;}
            if(!returned||world.DrainBehaviourDiagnostics().Length!=0)throw new Exception("NPC did not return to exact origin after leaving leash.");
        }
        // The same opt-in works without a TileMap using the actual static sprite's collider.
        ForgeSceneEntity Wall(double height)=>SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Static sprite wall",Enabled=true},
            new ForgeTransform2D(0,0,0,1,1)),tile),new SceneBox2D(12,height));
        foreach(bool sealedWall in new[]{false,true})
        {
            var wall=Wall(sealedWall?1000:80);
            using var world=EngineRuntimeService.StartScene(directory,[player,npc,wall],player,180,"WASD",tileMap:SceneTileMap.Empty);
            world.SetPaused(true);bool detoured=false;
            for(int i=0;i<240;i++)
            {
                world.Step();var pose=world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Transform;
                if(Math.Abs(pose.PositionX)<=6&&Math.Abs(pose.PositionY)<=(sealedWall?500:40))
                    throw new Exception("NPC crossed static wall.");
                detoured|=Math.Abs(pose.PositionY)>40;
            }
            var end=world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Transform;
            if(sealedWall?(end.PositionX!=-64||end.PositionY!=0):
                (!detoured||Math.Sqrt(Math.Pow(end.PositionX-64,2)+Math.Pow(end.PositionY,2))>16.01))
                throw new Exception("Static wall path did not detour or wait.");
            if(world.DrainBehaviourDiagnostics().Length!=0)throw new Exception("Static navigation fault.");
        }
        // A wall that spans the bounded search never permits direct fallback.
        var sealedMap=new SceneTileMap(32,Enumerable.Range(-20,41).Select(y=>new TileCell(0,y,tile,true,2)));
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,180,"WASD",tileMap:sealedMap))
        {
            world.SetPaused(true);for(int i=0;i<180;i++)world.Step();
            var pose=world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Transform;
            if(pose.PositionX!=-64||pose.PositionY!=0||world.DrainBehaviourDiagnostics().Length!=0)
                throw new Exception("NPC fell back to unsafe straight movement when no path existed.");
        }
        // A non-physical NPC uses actual committed positions, with both activation and state guards.
        var contactMovement=settings with{NavigateTiles=false,ApproachSpeed=1,ActivationKey="Npc.ContactOn"};
        var near=contactMovement.Write(ForgeSceneTransform2D.Write(npc,new ForgeTransform2D(48,0,12,1.5,1)));
        var far=contactMovement.Write(ForgeSceneTransform2D.Write(npc,new ForgeTransform2D(-36,0,12,1.5,1)));
        var contactScene=SceneTileMap.Empty.Write(scene with{Entities=[player,near]});
        var options=new EncounterContactSettings(npc.Id,player.Id,22,12,10,"Npc.ContactOn","Npc.State");
        var prepared=EncounterContactAuthoring.Prepare(contactScene,[contactScene],null,options);
        if(EncounterContactSettings.Existing(prepared.Draft.Document).Single()!=(prepared.Entry,npc.Id)||
            EncounterContactSettings.Reason(contactScene,near,prepared.Draft.Document) is null)
            throw new Exception("NPC contact route identification failed.");
        var contactWindow=new EncounterContactWindow(contactScene,near,null,_=>{});
        var dialog=contactWindow.ShowDialog<EncounterContactSettings?>(this);
        await Task.Delay(150);contactWindow.UpdateLayout();CaptureTestWindow(contactWindow,"npc-contact-authoring");
        if(contactWindow.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="EncounterContactObstacles").IsEnabled)throw new Exception("LOS option allowed a non-dynamic player.");
        contactWindow.Close(null);await dialog;
        var contactShape=EncounterContactEdit.Recognize(contactScene,prepared.Draft.Document,near)
            ??throw new Exception("Generated contact was not recognized for editing.");
        EncounterContactAuthoring.Prepared? editedContact=null;
        var editContactWindow=new EncounterContactWindow(contactScene,near,contactShape.Source,
            s=>editedContact=EncounterContactEdit.Apply(contactShape,s,[contactScene]),contactShape);
        var editContactDialog=editContactWindow.ShowDialog<EncounterContactSettings?>(this);
        await Task.Delay(150);editContactWindow.UpdateLayout();
        var editContactApply=editContactWindow.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EncounterContactCreate");
        if(editContactApply.IsEnabled||editContactWindow.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="EncounterContactObstacles").IsEnabled)
            throw new Exception("Contact edit did not lock identity or disable no-op.");
        editContactWindow.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="EncounterContactInterval").Text="0.4";
        editContactWindow.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="EncounterContactDamage").Text="7";
        if(!editContactApply.IsEnabled)throw new Exception("Contact editor rejected a valid numerical change.");
        CaptureTestWindow(editContactWindow,"npc-contact-edit");
        editContactApply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(await editContactDialog is null||editedContact is null)throw new Exception("Contact edit did not apply.");
        var editedShape=EncounterContactEdit.Recognize(contactScene,editedContact.Draft.Document,near)
            ??throw new Exception("Edited contact was not recognized.");
        if(editedShape.Entry!=contactShape.Entry||editedShape.Settings.IntervalTicks!=24||editedShape.Settings.Damage!=7||
            !editedContact.Draft.Document.Nodes.Select(n=>n.Id).SequenceEqual(contactShape.Source.Nodes.Select(n=>n.Id))||
            !editedContact.Draft.Document.Connections.SequenceEqual(contactShape.Source.Connections))
            throw new Exception("Contact edit changed identities or failed to update values.");
        editedContact.Draft.Undo(false);
        if(!ReferenceEquals(editedContact.Draft.Document,contactShape.Source))
            throw new Exception("Contact edit did not undo atomically.");

        using(var world=EngineRuntimeService.StartScene(directory,contactScene.Entities,player,180,"WASD",
            graph:prepared.Draft.Compile(),session:GraphSessionState.FromValues([new("Npc.ContactOn",1)]),tileMap:SceneTileMap.Empty))
        {
            world.SetPaused(true);
            void Steps(int count){for(int i=0;i<count;i++)world.Step();}
            Steps(11);if(world.PlayerHealth!=100)throw new Exception("Contact timer fired early.");
            Steps(2);if(world.PlayerHealth!=90)throw new Exception("Near NPC did not apply contact.");
            world.SessionState.TryWrite("Npc.ContactOn",0);
            Steps(12);if(world.PlayerHealth!=90)throw new Exception("Inactive NPC applied contact.");
            world.SessionState.TryWrite("Npc.ContactOn",1);
            Steps(12);if(world.PlayerHealth!=80)throw new Exception("Contact did not resume.");
        }
        using(var world=EngineRuntimeService.StartScene(directory,[player,far],player,180,"WASD",
            graph:prepared.Draft.Compile(),session:GraphSessionState.FromValues([new("Npc.ContactOn",1)]),tileMap:SceneTileMap.Empty))
        {
            world.SetPaused(true);for(int i=0;i<36;i++)world.Step();
            if(world.PlayerHealth!=100)throw new Exception("Far NPC applied contact.");
        }
        // A solid obstruction blocks only the explicitly enabled contact rule; sensors do not.
        var losPlayer=SceneBox2D.Write(player,new SceneBox2D(4,4,Dynamic:true,Gravity:0,FixedRotation:true));
        var losScene=contactScene with{Entities=[losPlayer,near]};
        EncounterContactAuthoring.Prepared? losPrepared=null;
        var losWindow=new EncounterContactWindow(losScene,near,null,s=>losPrepared=EncounterContactAuthoring.Prepare(losScene,[losScene],null,s));
        var losDialog=losWindow.ShowDialog<EncounterContactSettings?>(this);
        await Task.Delay(150);losWindow.UpdateLayout();
        var losCheck=losWindow.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="EncounterContactObstacles");
        if(!losCheck.IsEnabled||losCheck.IsChecked==true)throw new Exception("LOS option eligibility/default wrong.");
        losCheck.IsChecked=true;
        losWindow.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="EncounterContactInterval").Text="0.2";
        CaptureTestWindow(losWindow,"npc-contact-authoring");
        losWindow.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EncounterContactCreate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(await Task.WhenAny(losDialog,Task.Delay(3000))!=losDialog){losWindow.Close(null);throw new Exception("LOS wizard did not close.");}
        var losAccepted=await losDialog;
        if(losAccepted is not {CheckObstacles:true}||losPrepared is null)throw new Exception("LOS wizard failed.");
        var losGraph=losPrepared.Draft.Document;
        var losGuard=losGraph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchRay2D);
        if(!EncounterContactSettings.IsObstacleGuard(losGuard,losPlayer.Id,near.Id)||EncounterContactSettings.Existing(losGraph).Single().Entry!=losPrepared.Entry||
            !NpcRelationshipSettings.TryContact(losGraph,losPrepared.Entry,near.Id,losPlayer.Id,"Npc.State",out _,out _,"Npc.ContactOn"))throw new Exception("LOS graph identity/recognition.");
        var losWall=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Enabled=true,Name="Obstruction"},new ForgeTransform2D(56,0,0,1,1)),new SceneBox2D(4,60));
        var losSensor=SceneBox2D.Write(losWall,new SceneBox2D(4,60,IsTrigger:true));
        var losCoincident=ForgeSceneTransform2D.Write(near,ForgeSceneTransform2D.Read(losPlayer));
        var losTiny=ForgeSceneTransform2D.Write(near,ForgeSceneTransform2D.Read(losPlayer) with{PositionX=ForgeSceneTransform2D.Read(losPlayer).PositionX+.001});
        var compiledLos=losPrepared.Draft.Compile();
        foreach(var (scenario,entities,expectedHealth) in new (string,ForgeSceneEntity[],int)[]{("clear",[losPlayer,near],90),("solid",[losPlayer,near,losWall],100),("sensor",[losPlayer,near,losSensor],90),("coincident",[losPlayer,losCoincident],90),("subresolution",[losPlayer,losTiny],100)})
        {
            using var losWorld=EngineRuntimeService.StartScene(directory,entities,losPlayer,180,"WASD",graph:compiledLos,session:GraphSessionState.FromValues([new("Npc.ContactOn",1)]),tileMap:SceneTileMap.Empty);
            losWorld.SetPaused(true);for(int i=0;i<13;i++)losWorld.Step();
            var positions=losWorld.CaptureSnapshot().Where(e=>e.Id==losPlayer.Id||e.Id==near.Id).Select(e=>e.Id+":"+e.Transform.PositionX.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+e.Transform.PositionY.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            var query=new GraphRayQuery(losPlayer.Id,near.Id,1,255,false){CoincidentClear=true};
            bool available=((IGraphRayReader)losWorld).TryReadRay(in query,out bool obstruction);
            Console.WriteLine($"NPC contact {scenario}: expected health {expectedHealth}, actual {losWorld.PlayerHealth}; ray available={available}, obstacle={obstruction}, state={losWorld.SessionState.Read("Npc.State")}; {string.Join(";",positions)}");
            if(losWorld.PlayerHealth!=expectedHealth||!available||obstruction!=(expectedHealth==100))
                throw new Exception("Native LOS result wrong for "+scenario+": "+losWorld.PlayerHealth);
        }
        bool staleLos=false;try{EncounterContactSettings.ValidateObstacleGuards(contactScene,losGraph);}catch(InvalidDataException){staleLos=true;}
        if(!staleLos)throw new Exception("LOS accepted a changed nonphysical player.");
        // A shared reputation threshold controls existing NPC movement and its previously authored contact.
        var relationNpc=(contactMovement with{ActivationKey=""}).Write(near);
        var relationScene=contactScene with{Entities=[player,relationNpc]};
        var rawContact=EncounterContactAuthoring.Prepare(relationScene,[relationScene],null,options with{ActivationKey=""});
        var source=new SceneGraphSource(rawContact.Draft.Document,GraphJson.Serialize(rawContact.Draft.Document));
        var report=new ProjectSharedKeyReport([new("Faction.Reputation",[],InitialValue:5)],1,1,0,false);
        var relation=new NpcRelationshipSettings(npc.Id,"Faction.Reputation",NpcRelationshipSettings.Output(relationNpc),"lt",0);
        var plan=NpcRelationshipAuthoring.Create(relationScene,relation,source.Document,report);
        var authored=NpcRelationshipAuthoring.Prepare(plan,[plan.Scene],source);
        var configured=plan.Scene.Entities.Single(e=>e.Id==npc.Id);
        if(SceneDecorBehaviour.Read(configured)?.ActivationKey!=relation.Activation||
            NpcRelationshipSettings.Existing(authored.Draft.Document,configured)!=authored.Entry||
            EncounterContactSettings.Existing(authored.Draft.Document).Single().Entry!=rawContact.Entry)
            throw new Exception("NPC relation did not preserve existing contact identity.");
        NpcRelationshipAuthoring.RequireActions(authored.Draft.Document,authored);
        var relationEditShape=NpcRelationshipEdit.Recognize(plan.Scene,authored.Draft.Document,configured)
            ??throw new Exception("Generated relationship not recognized.");
        var editedRelation=NpcRelationshipEdit.Apply(relationEditShape,relation with{Operation="ge",Threshold=2},[plan.Scene]);
        if(!editedRelation.Draft.Document.Nodes.Select(n=>n.Id).SequenceEqual(authored.Draft.Document.Nodes.Select(n=>n.Id))||
            !editedRelation.Draft.Document.Connections.SequenceEqual(authored.Draft.Document.Connections))
            throw new Exception("Relation edit changed generated IDs or connections.");
        editedRelation.Draft.Undo(false);
        if(!ReferenceEquals(editedRelation.Draft.Document,relationEditShape.Source))throw new Exception("Relation edit was not one Undo.");
        var relatedContact=EncounterContactEdit.Recognize(plan.Scene,authored.Draft.Document,configured)
            ??throw new Exception("Contact with relationship guard was not recognized.");
        var relatedEdited=EncounterContactEdit.Apply(relatedContact,relatedContact.Settings with{Damage=8},[plan.Scene]);
        if(NpcRelationshipSettings.Existing(relatedEdited.Draft.Document,configured)!=authored.Entry||
            !relatedEdited.Draft.Document.Connections.SequenceEqual(authored.Draft.Document.Connections))
            throw new Exception("Contact edit altered relationship logic.");

        authored.Draft.Undo(false);bool rejected=false;
        try{NpcRelationshipAuthoring.RequireActions(authored.Draft.Document,authored);}catch(InvalidOperationException){rejected=true;}
        if(!rejected)throw new Exception("Undone relation would publish scene activation.");
        authored.Draft.Undo(true);NpcRelationshipAuthoring.RequireActions(authored.Draft.Document,authored);
        var relationWindow=new NpcRelationshipWindow(relationScene,relationNpc,source.Document,report,_=>{});
        var relationDialog=relationWindow.ShowDialog<NpcRelationshipSettings?>(this);
        await Task.Delay(150);relationWindow.UpdateLayout();CaptureTestWindow(relationWindow,"npc-relationship-authoring");
        relationWindow.Close(null);await relationDialog;
        using(var world=EngineRuntimeService.StartScene(directory,plan.Scene.Entities,player,180,"WASD",
            graph:authored.Draft.Compile(),session:GraphSessionState.FromValues([new("Faction.Reputation",5),new(relation.Activation,1)]),tileMap:SceneTileMap.Empty))
        {
            world.SetPaused(true);
            void Steps(int count){for(int i=0;i<count;i++)world.Step();}
            Steps(24);
            if(world.SessionState.Read(relation.Activation)!=0||world.PlayerHealth!=100)
                throw new Exception("Reputation was not reapplied on scene start.");
            world.SessionState.TryWrite("Faction.Reputation",-1);Steps(24);
            if(world.SessionState.Read(relation.Activation)!=1||world.PlayerHealth>=100)
                throw new Exception("Reputation did not activate existing NPC contact.");
            world.SessionState.TryWrite("Faction.Reputation",5);Steps(2);int remaining=world.PlayerHealth;Steps(24);
            if(world.SessionState.Read(relation.Activation)!=0||world.PlayerHealth!=remaining)
                throw new Exception("Reputation did not deactivate NPC contact.");
        }
        // Add health to an already configured NPC, retaining the contact and reputation graph identities.
        var healthReadyNpc=ForgeSceneSprite2D.Write(configured,tile);
        var healthReadyScene=plan.Scene with{Entities=[player,healthReadyNpc]};
        var healthNpc=ForgeSceneTransform2D.WritePersistWorld(SceneNpcHealth2D.Write(healthReadyNpc,new SceneNpcHealth2D(30)),true);
        var healthScene=healthReadyScene with{Entities=[player,healthNpc]};
        SceneNpcHealth2D.ValidateScene(healthScene.Entities,player.Id);
        var relationSource=new SceneGraphSource(authored.Draft.Document,GraphJson.Serialize(authored.Draft.Document));
        var healthDraft=NpcHealthAuthoring.Prepare(healthReadyScene,healthScene,[healthScene],relationSource,healthReadyNpc)
            ??throw new Exception("Existing contact was not guarded.");
        NpcHealthAuthoring.RequireGuard(healthDraft.Draft.Document,healthScene,npc.Id,rawContact.Entry);
        if(EncounterContactSettings.Existing(healthDraft.Draft.Document).Single().Entry!=rawContact.Entry||
            NpcRelationshipSettings.Existing(healthDraft.Draft.Document,healthNpc)!=authored.Entry)
            throw new Exception("NPC health displaced existing systems.");
        healthDraft.Draft.Undo(false);rejected=false;
        try{NpcHealthAuthoring.RequireGuard(healthDraft.Draft.Document,healthScene,npc.Id,rawContact.Entry);}catch(InvalidOperationException){rejected=true;}
        if(!rejected)throw new Exception("Unguarded contact accepted.");
        healthDraft.Draft.Undo(true);
        var healthWindow=new BreakableWindow(healthNpc,npcHealth:true);
        var healthDialog=healthWindow.ShowDialog<BreakableEdit?>(this);
        await Task.Delay(150);healthWindow.UpdateLayout();CaptureTestWindow(healthWindow,"npc-health-authoring");
        healthWindow.Close(null);await healthDialog;
        string damage=SceneNpcHealth2D.DamageKey(npc.Id),latch=SceneNpcHealth2D.LatchKey(npc.Id),reward="NPC.DefeatReward";
        var reaction=healthDraft.Draft.EnsureBreakableEvent(healthScene,npc.Id,40,1200,900);
        var rewardEnd=healthDraft.Draft.Document.Connections.Single(e=>e.FromNodeId==reaction).ToNodeId;
        Guid award=healthDraft.Draft.AddNode(GraphNodeTypes.CommandSessionInt,400,1200);
        healthDraft.Draft.SetProperties(award,reward,null,1,sessionOperation:"add");
        healthDraft.Draft.Connect(reaction,"out",award);healthDraft.Draft.Connect(award,"out",rewardEnd);
        var compiled=healthDraft.Draft.Compile();
        if(!SceneWorldPersistence.Eligible(healthScene.Entities,player.Id,healthNpc))throw new Exception("Persistent NPC not eligible.");
        GraphSessionState saved;SavedWorldObject[] savedNpcWorld;
        using(var world=EngineRuntimeService.StartScene(directory,healthScene.Entities,player,180,"WASD",
            graph:compiled,session:GraphSessionState.FromValues([new("Faction.Reputation",-1)]),tileMap:SceneTileMap.Empty,sceneId:scene.SceneId))
        {
            world.SetPaused(true);for(int i=0;i<24;i++)world.Step();
            if(world.PlayerHealth>=100)throw new Exception("Living NPC lost contact.");
            world.SessionState.TryWrite(damage,15);world.Step();
            if(!world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Visible||world.SessionState.Read(latch)!=0)
                throw new Exception("Partial NPC damage caused defeat.");
            world.SessionState.TryWrite(damage,35);world.Step();
            var defeated=world.CaptureSnapshot().Single(e=>e.Id==npc.Id);
            int after=world.PlayerHealth;
            for(int i=0;i<36;i++)world.Step();
            if(defeated.Visible||world.SessionState.Read(latch)!=1||world.SessionState.Read(damage)!=30||
                world.SessionState.Read(reward)!=1||world.PlayerHealth!=after||world.SessionState.Read("Npc.State")!=3||
                world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Transform!=defeated.Transform)
                throw new Exception("NPC defeat did not stop movement/contact or award exactly once.");
            world.SessionState.TryWrite(damage,0);world.SetPreviewVisibility(npc.Id,true);world.Step();
            if(world.CaptureSnapshot().Single(e=>e.Id==npc.Id).Visible||world.SessionState.Read(latch)!=1||world.SessionState.Read(reward)!=1)
                throw new Exception("NPC defeat was not persistent.");
            saved=GraphSessionState.FromValues(world.SessionState.Inspect());savedNpcWorld=world.CaptureWorldObjects();
            if(savedNpcWorld.Single().Visible||savedNpcWorld.Single().Pose is null)throw new Exception("Defeated NPC world snapshot missing.");
        }
        using(var restored=EngineRuntimeService.StartScene(directory,healthScene.Entities,player,180,"WASD",graph:compiled,
            session:saved,tileMap:SceneTileMap.Empty,sceneId:scene.SceneId,worldObjects:savedNpcWorld))
        {
            restored.SetPaused(true);for(int i=0;i<36;i++)restored.Step();
            if(restored.CaptureSnapshot().Single(e=>e.Id==npc.Id).Visible||restored.PlayerHealth!=100||
                restored.SessionState.Read(latch)!=1||restored.SessionState.Read(reward)!=1||
                restored.CaptureWorldObjects().Single().X!=savedNpcWorld.Single().X)
                throw new Exception("Restored NPC defeat revived NPC or repeated award.");
        }
        // A live patrol must continue its original waypoint and origin instead of re-anchoring to the saved position.
        var patrolSettings=settings with{NavigateTiles=false,DetectionRadius=48,Route="64,0;64,32",RoutePingPong=true,StateKey="SavedNpc.State"};
        var patrolNpc=ForgeSceneTransform2D.WritePersistWorld(patrolSettings.Write(ForgeSceneTransform2D.Write(
            healthReadyNpc,new ForgeTransform2D(-800,25,12,1.5,1))),true);
        ForgeSceneEntity[] patrolEntities=[player,patrolNpc];
        SavedWorldObject[] patrolState;GraphSessionState patrolKeys;ForgeTransform2D continuousPose;
        using(var continuous=EngineRuntimeService.StartScene(directory,patrolEntities,player,180,"WASD",tileMap:SceneTileMap.Empty,sceneId:scene.SceneId))
        {
            continuous.SetPaused(true);
            for(int i=0;i<80;i++)continuous.Step();
            patrolState=continuous.CaptureWorldObjects();patrolKeys=continuous.SessionState.Clone();
            var point=patrolState.Single();
            if(point.Encounter is not {OriginX:-800,OriginY:25,Mode:0,RouteIndex:>0}||point.X==-800&&point.Y==25)
                throw new Exception("Patrol state did not capture original origin and active waypoint.");
            for(int i=0;i<30;i++)continuous.Step();
            continuousPose=continuous.CaptureSnapshot().Single(x=>x.Id==patrolNpc.Id).Transform;
        }
        using(var resumed=EngineRuntimeService.StartScene(directory,patrolEntities,player,180,"WASD",tileMap:SceneTileMap.Empty,
            session:patrolKeys,sceneId:scene.SceneId,worldObjects:patrolState))
        {
            resumed.SetPaused(true);
            if(!resumed.CaptureWorldObjects().SequenceEqual(patrolState))throw new Exception("Patrol restore changed checkpoint pose/route.");
            for(int i=0;i<30;i++)resumed.Step();
            var resumedPose=resumed.CaptureSnapshot().Single(x=>x.Id==patrolNpc.Id).Transform;
            if(resumedPose!=continuousPose)throw new Exception("Resumed NPC shifted its patrol origin or waypoint.");
        }
        if(SceneWorldPersistence.ValidSaved((patrolSettings with{Route="32,0"}).Write(patrolNpc),player.Id,patrolState.Single(),patrolKeys.Read))
            throw new Exception("Edited patrol route accepted an incompatible movement state.");
        // Reuse the authored contact fixture to verify the existing dashboard route, cancellation, and persistence.
        await _projectService.SaveSceneAsync(project,contactScene);
        var savedContactScene=await _projectService.LoadMainSceneAsync(project);
        var savedContactGraph=await ProjectService.SaveSceneGraphAsync(project,savedContactScene,prepared.Draft.Document,null);
        await ShowProjectAsync(project);RefreshHierarchy(npc.Id);
        byte[] contactSceneBytes=File.ReadAllBytes(savedContactScene.SceneFilePath);
        static T ContactControl<T>(Control parent,string name) where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static async Task ContactUntil(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        async Task<EncounterContactWindow> OpenContactEdit()
        {
            OnGameSystemsClick(this,new RoutedEventArgs());
            await ContactUntil(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Contact dashboard did not open.");
            var dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
            var rows=ContactControl<ListBox>(dashboard,"GameSystemsRows");
            rows.SelectedItem=rows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow row&&row.Kind==GameSystemsWindow.SystemKind.NpcContact);
            if(ContactControl<ComboBox>(dashboard,"GameSystemsTarget").SelectedItem is not GameSystemsWindow.Target {ExistingWizard:true} target||
                target.Entity!=npc.Id||target.Node.HasValue||!target.Available)
                throw new Exception("Existing contact did not route to the selected NPC's authoring window.");
            ContactControl<Button>(dashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await ContactUntil(()=>OwnedWindows.OfType<EncounterContactWindow>().Any(w=>w.IsVisible),"Existing contact authoring window not opened.");
            return OwnedWindows.OfType<EncounterContactWindow>().Single(w=>w.IsVisible);
        }
        var cancelledContact=await OpenContactEdit();
        ContactControl<TextBox>(cancelledContact,"EncounterContactDamage").Text="8";
        ContactControl<Button>(cancelledContact,"EncounterContactCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ContactUntil(()=>!cancelledContact.IsVisible&&!_confirming,"Contact edit cancel failed.");
        if(!contactSceneBytes.SequenceEqual(File.ReadAllBytes(savedContactScene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,savedContactScene))?.Digest!=savedContactGraph.Digest)
            throw new Exception("Cancelled existing contact edit modified authored source.");
        var actualContact=await OpenContactEdit();
        if(ContactControl<TextBox>(actualContact,"EncounterContactDamage").Text!="10"||
            ContactControl<Button>(actualContact,"EncounterContactCreate").IsEnabled)
            throw new Exception("Existing contact did not reopen its unchanged values after cancel.");
        ContactControl<TextBox>(actualContact,"EncounterContactDamage").Text="7";
        ContactControl<TextBox>(actualContact,"EncounterContactInterval").Text="0.4";
        var applyContact=ContactControl<Button>(actualContact,"EncounterContactCreate");
        await ContactUntil(()=>applyContact.IsEnabled,"Valid contact numeric edit unavailable.");
        actualContact.UpdateLayout();await Task.Delay(130);CaptureTestWindow(actualContact,"npc-contact-edit-existing");
        applyContact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ContactUntil(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Contact edit draft missing.");
        var contactGraphWindow=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if((await ProjectService.ReadSceneGraphSourceAsync(project,savedContactScene))?.Digest!=savedContactGraph.Digest)
            throw new Exception("Contact applied before graph save.");
        ContactControl<Button>(contactGraphWindow,"GraphSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ContactUntil(()=>!contactGraphWindow.IsVisible&&!_confirming,"Contact edit graph did not save.");
        var reopenedContactScene=await _projectService.LoadMainSceneAsync(project);
        var reopenedContactGraph=await ProjectService.ReadSceneGraphSourceAsync(project,reopenedContactScene)??throw new Exception("Saved contact missing.");
        var reopenedContactShape=EncounterContactEdit.Recognize(reopenedContactScene,reopenedContactGraph.Document,reopenedContactScene.Entities.Single(e=>e.Id==npc.Id))
            ??throw new Exception("Saved edited contact not recognized.");
        if(reopenedContactShape.Entry!=prepared.Entry||reopenedContactShape.Settings.Damage!=7||reopenedContactShape.Settings.IntervalTicks!=24||
            !reopenedContactGraph.Document.Nodes.Select(n=>n.Id).SequenceEqual(savedContactGraph.Document.Nodes.Select(n=>n.Id))||
            !reopenedContactGraph.Document.Connections.SequenceEqual(savedContactGraph.Document.Connections)||
            _selectedEntityId!=npc.Id)throw new Exception("Existing contact edit failed to preserve identity, links or selection.");
        var editedAsset=await ProjectService.LoadSceneGraphAsync(project,reopenedContactScene)??throw new Exception("Edited contact graph missing.");
        using(var editedWorld=EngineRuntimeService.StartScene(directory,reopenedContactScene.Entities,player,180,"WASD",
            graph:editedAsset.Compiled,session:GraphSessionState.FromValues([new("Npc.ContactOn",1)]),tileMap:SceneTileMap.Empty))
        {
            editedWorld.SetPaused(true);for(int i=0;i<23;i++)editedWorld.Step();
            if(editedWorld.PlayerHealth!=100)throw new Exception("Edited interval fired too early.");
            for(int i=0;i<2;i++)editedWorld.Step();
            if(editedWorld.PlayerHealth!=93)throw new Exception("Edited contact amount or interval had no runtime effect.");
        }
        var reopenedContact=await OpenContactEdit();
        if(ContactControl<TextBox>(reopenedContact,"EncounterContactDamage").Text!="7")throw new Exception("Saved contact value did not reopen.");
        reopenedContact.Close();await ContactUntil(()=>!reopenedContact.IsVisible&&!_confirming,"Reopened contact edit did not close.");
        // Reuse the pre-existing relationship fixture and its exact generated contact through the real dashboard.
        await _projectService.SaveSceneAsync(project,plan.Scene with{SourceRevision=reopenedContactScene.SourceRevision});
        var savedRelationScene=await _projectService.LoadMainSceneAsync(project);
        var savedRelationGraph=await ProjectService.SaveSceneGraphAsync(project,savedRelationScene,authored.Draft.Document,reopenedContactGraph.Digest);
        await ShowProjectAsync(project);RefreshHierarchy(npc.Id);
        byte[] relationSceneBytes=File.ReadAllBytes(savedRelationScene.SceneFilePath);
        async Task<NpcRelationshipWindow> OpenRelationEdit()
        {
            OnGameSystemsClick(this,new RoutedEventArgs());
            await ContactUntil(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Relationship dashboard did not open.");
            var dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
            var rows=ContactControl<ListBox>(dashboard,"GameSystemsRows");
            rows.SelectedItem=rows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow row&&row.Kind==GameSystemsWindow.SystemKind.NpcRelationship);
            if(ContactControl<ComboBox>(dashboard,"GameSystemsTarget").SelectedItem is not GameSystemsWindow.Target {ExistingWizard:true} target||
                target.Entity!=npc.Id||target.Node.HasValue||!target.Available)
                throw new Exception("Existing relation did not route to the selected NPC authoring window.");
            ContactControl<Button>(dashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await ContactUntil(()=>OwnedWindows.OfType<NpcRelationshipWindow>().Any(w=>w.IsVisible),"Existing relationship wizard missing.");
            return OwnedWindows.OfType<NpcRelationshipWindow>().Single(w=>w.IsVisible);
        }
        var cancelRelation=await OpenRelationEdit();
        ContactControl<NumericUpDown>(cancelRelation,"RelationshipThreshold").Value=3;
        ContactControl<Button>(cancelRelation,"RelationshipCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ContactUntil(()=>!cancelRelation.IsVisible&&!_confirming,"Relationship cancel did not close.");
        if((await ProjectService.ReadSceneGraphSourceAsync(project,savedRelationScene))?.Digest!=savedRelationGraph.Digest||
            !relationSceneBytes.SequenceEqual(File.ReadAllBytes(savedRelationScene.SceneFilePath)))
            throw new Exception("Cancelled relationship edit changed source.");
        var actualRelation=await OpenRelationEdit();
        var applyRelation=ContactControl<Button>(actualRelation,"RelationshipCreate");
        if(applyRelation.IsEnabled||ContactControl<ComboBox>(actualRelation,"RelationshipKey").IsEnabled||
            ContactControl<NumericUpDown>(actualRelation,"RelationshipThreshold").Value!=0)
            throw new Exception("Existing relationship editor did not lock shared value or restore prior values.");
        ContactControl<ComboBox>(actualRelation,"RelationshipOperation").SelectedIndex=1;
        ContactControl<NumericUpDown>(actualRelation,"RelationshipThreshold").Value=2;
        await ContactUntil(()=>applyRelation.IsEnabled,"Valid relation condition edit unavailable.");
        actualRelation.UpdateLayout();await Task.Delay(130);CaptureTestWindow(actualRelation,"npc-relationship-authoring");
        applyRelation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ContactUntil(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Relationship edit draft missing.");
        var relationGraphWindow=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if((await ProjectService.ReadSceneGraphSourceAsync(project,savedRelationScene))?.Digest!=savedRelationGraph.Digest)
            throw new Exception("Relationship edit wrote before explicit graph save.");
        ContactControl<Button>(relationGraphWindow,"GraphSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ContactUntil(()=>!relationGraphWindow.IsVisible&&!_confirming,"Relationship edit graph did not save.");
        var reopenedRelationScene=await _projectService.LoadMainSceneAsync(project);
        var reopenedRelationGraph=await ProjectService.ReadSceneGraphSourceAsync(project,reopenedRelationScene)??throw new Exception("Saved relation missing.");
        var restoredRelation=NpcRelationshipEdit.Recognize(reopenedRelationScene,reopenedRelationGraph.Document,reopenedRelationScene.Entities.Single(e=>e.Id==npc.Id))
            ??throw new Exception("Edited relation not recognized.");
        if(restoredRelation.Settings!=(relation with{Operation="ge",Threshold=2})||restoredRelation.Entry!=authored.Entry||
            !reopenedRelationGraph.Document.Nodes.Select(n=>n.Id).SequenceEqual(savedRelationGraph.Document.Nodes.Select(n=>n.Id))||
            !reopenedRelationGraph.Document.Connections.SequenceEqual(savedRelationGraph.Document.Connections)||
            !relationSceneBytes.SequenceEqual(File.ReadAllBytes(reopenedRelationScene.SceneFilePath))||_selectedEntityId!=npc.Id)
            throw new Exception("Relation edit changed scene or graph identities, or lost its values.");
        var restoredAsset=await ProjectService.LoadSceneGraphAsync(project,reopenedRelationScene)??throw new Exception("Edited relation graph missing.");
        using(var relationWorld=EngineRuntimeService.StartScene(directory,reopenedRelationScene.Entities,player,180,"WASD",
            graph:restoredAsset.Compiled,session:GraphSessionState.FromValues([new("Faction.Reputation",3)]),tileMap:SceneTileMap.Empty))
        {
            relationWorld.SetPaused(true);for(int i=0;i<24;i++)relationWorld.Step();
            if(relationWorld.SessionState.Read(relation.Activation)!=1)throw new Exception("Edited relationship Start branch did not activate.");
            relationWorld.SessionState.TryWrite("Faction.Reputation",1);for(int i=0;i<24;i++)relationWorld.Step();
            if(relationWorld.SessionState.Read(relation.Activation)!=0)throw new Exception("Edited relationship watcher did not deactivate.");
        }
        var reopenRelation=await OpenRelationEdit();
        if(ContactControl<NumericUpDown>(reopenRelation,"RelationshipThreshold").Value!=2||
            ContactControl<ComboBox>(reopenRelation,"RelationshipOperation").SelectedIndex!=1)
            throw new Exception("Saved relationship condition did not reopen.");
        reopenRelation.Close();await ContactUntil(()=>!reopenRelation.IsVisible&&!_confirming,"Reopened relationship did not close.");
    }
}
