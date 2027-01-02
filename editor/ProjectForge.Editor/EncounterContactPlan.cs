using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Ordinary fixed-tick gameplay contact for a configured 2D NPC. No physics body or weapon simulation.</summary>
internal sealed record EncounterContactSettings(Guid Npc,Guid Player,int Radius,int IntervalTicks,int Damage,string ActivationKey,string StateKey,bool CheckObstacles=false)
{
    internal const int MaximumContacts=8;
    internal bool IsValid=>Npc!=Guid.Empty&&Player!=Guid.Empty&&Npc!=Player&&Radius is >=1 and <=500&&
        IntervalTicks is >=12 and <=600&&Damage is >=1 and <=100&&
        (ActivationKey==""||GraphNodeTypes.IsSessionWatchKey(ActivationKey))&&(StateKey==""||GraphNodeTypes.IsSessionWatchKey(StateKey))&&
        (ActivationKey==""||ActivationKey!=StateKey);

    /// <summary>Obstruction uses only actual solver bodies in the configured player's collision filter.</summary>
    internal static SceneBox2D? ObstacleFilter(ForgeSceneManifest scene,Guid player)=>
        ScenePlayer.Read(scene).Id==player&&scene.Entities.SingleOrDefault(e=>e.Id==player&&e.Enabled) is {} entity&&
        SceneBox2D.Read(entity) is {Dynamic:true,IsTrigger:false,Moving:false,OneWay:false,CollidesWith:>0} shape?shape:null;
    internal static bool IsObstacleGuard(GraphNode node,Guid player,Guid npc)=>node.NodeTypeId==GraphNodeTypes.BranchRay2D&&node.Properties.Count==6&&
        SceneGraphDraft.ReadId(node,"entity_id")==player&&SceneGraphDraft.ReadId(node,"other_entity_id")==npc&&
        node.Properties.TryGetValue("coincident_clear",out var clear)&&clear.ValueKind==System.Text.Json.JsonValueKind.True&&
        node.Properties.TryGetValue("include_sensors",out var sensors)&&sensors.ValueKind==System.Text.Json.JsonValueKind.False&&
        int.TryParse(SceneGraphDraft.ReadValue(node,"layer"),out int layer)&&int.TryParse(SceneGraphDraft.ReadValue(node,"mask"),out int mask)&&mask>0&&GraphNodeTypes.ValidRayFilter(layer,mask);
    internal static void ValidateObstacleGuards(ForgeSceneManifest scene,GraphDocument doc)
    {
        foreach(var node in doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchRay2D&&n.Properties.ContainsKey("coincident_clear")))
        {
            if(ScenePlayer.Read(scene).Id is not Guid player||SceneGraphDraft.ReadId(node,"other_entity_id") is not Guid npc||!IsObstacleGuard(node,player,npc)||ObstacleFilter(scene,player) is not {} filter||
                !scene.Entities.Any(e=>e.Id==npc&&e.Enabled&&SceneBox2D.Read(e) is null&&SceneDecorBehaviour.Read(e) is {Mode:"encounter",IsValid:true})||
                SceneGraphDraft.ReadValue(node,"layer")!=filter.Layer.ToString(System.Globalization.CultureInfo.InvariantCulture)||SceneGraphDraft.ReadValue(node,"mask")!=filter.CollidesWith.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw new InvalidDataException(ProjectItems.L("Проверка преград NPC требует динамического игрока и его текущих слоя и маски. Откройте настройки луча или уберите проверку.","NPC obstruction check requires a dynamic player and its current layer/mask. Review ray settings or remove the check."));
        }
    }

    /// <summary>Identify the existing timer route through its actual pair and health action, not an object name.</summary>
    internal static (Guid Entry,Guid Npc)[] Existing(GraphDocument? graph)
    {
        if(graph is null)return [];
        var nodes=graph.Nodes.ToDictionary(n=>n.Id);
        GraphNode? Next(GraphNode n,string port)
        {
            var edge=graph.Connections.FirstOrDefault(e=>e.FromNodeId==n.Id&&e.FromPortId==port);
            return edge is null?null:nodes.GetValueOrDefault(edge.ToNodeId);
        }
        var found=new List<(Guid Entry,Guid Npc)>();
        foreach(var timer in graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer))
        {
            var node=Next(timer,"out");
            for(int i=0;i<3&&node is {NodeTypeId:GraphNodeTypes.BranchSessionInt};i++)node=Next(node,"true");
            if(node is not {NodeTypeId:GraphNodeTypes.BranchDistance2D}||SceneGraphDraft.ReadId(node,"entity_id") is not Guid npc||
                SceneGraphDraft.ReadId(node,"other_entity_id") is not Guid other||npc==other)continue;
            var action=Next(node,"true");
            if(action is {NodeTypeId:GraphNodeTypes.BranchRay2D})action=Next(action,"false");
            if(action is not {NodeTypeId:GraphNodeTypes.ChangeHealth} health||
                !int.TryParse(SceneGraphDraft.ReadValue(health,"value"),System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,out int damage)||damage>=0)continue;
            found.Add((timer.Id,npc));
        }
        return found.ToArray();
    }
    internal static string? Reason(ForgeSceneManifest scene,ForgeSceneEntity npc,GraphDocument? graph)
    {
        string L(string ru,string en)=>ProjectItems.L(ru,en);
        if(ScenePlayer.Read(scene).Id is not Guid player||!scene.Entities.Any(e=>e.Id==player&&e.Enabled&&SceneBox2D.Read(e) is {IsTrigger:false}))
            return L("Сначала создайте игрока с обычным коллайдером.","Create a player with a solid collider first.");
        if(!npc.Enabled||npc.Id==player||npc.PrefabInstance is not null||SceneBox2D.Read(npc) is not null||
            ScenePrimitives3D.Read(scene).Length!=0||SceneDecorBehaviour.Read(npc) is not {Mode:"encounter",IsValid:true} movement)
            return L("Нужен отдельный активный 2D NPC с настроенным поведением.","An active standalone 2D NPC with configured behaviour is required.");
        if(Math.Max(1,Math.Ceiling(movement.StopDistance))>Math.Floor(movement.DetectionRadius))
            return L("Слишком мала разница между радиусом обнаружения и дистанцией остановки.","Detection radius and stop distance leave no integer contact radius.");
        if(Existing(graph).Any(c=>c.Npc==npc.Id))return L("Игровой контакт уже настроен. Откройте его граф.","Gameplay contact is already configured. Open its graph.");
        if(Existing(graph).Length>=MaximumContacts||graph is {} source&&source.Events.Length>=64)
            return L("Достигнут предел событий контакта на сцене.","The scene contact-event limit has been reached.");
        if(movement.StateKey.Length>0)
        {
            var usage=SceneSessionKeyCatalog.Collect(graph,SceneHud.Read(scene),scene.Entities).SingleOrDefault(k=>k.Key==movement.StateKey);
            if(usage is null||usage.GraphWrites!=0||usage.BehaviourWrites!=1)
                return L("Ключ состояния NPC должен иметь единственного писателя.","The NPC state key must have a single known writer.");
        }
        return null;
    }
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? graph)
    {
        if(!IsValid||ScenePlayer.Read(scene).Id!=Player||scene.Entities.SingleOrDefault(e=>e.Id==Npc) is not {} npc||
            Reason(scene,npc,graph) is not null||SceneDecorBehaviour.Read(npc) is not {} movement)return false;
        return (!CheckObstacles||ObstacleFilter(scene,Player).HasValue)&&Radius>=movement.StopDistance&&
            Radius<=movement.DetectionRadius&&ActivationKey==movement.ActivationKey&&StateKey==movement.StateKey;
    }
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L("Настройка игрового контакта недоступна.","Gameplay contact is unavailable."));
}
internal static class EncounterContactAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static Prepared Prepare(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source,EncounterContactSettings settings)
    {
        if(!settings.SourcesAvailable(scene,source?.Document))throw EncounterContactSettings.Unavailable();
        var colliders=ProjectService.GraphColliderTargets(scene);var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(scene));
        var baseline=draft.Document;Guid entry=draft.InsertEncounterContact(scene,settings);_=draft.Compile();
        EncounterContactSettings.ValidateObstacleGuards(scene,draft.Document);
        return new(draft,baseline,entry);
    }
}
internal sealed partial class SceneGraphDraft
{
    /// <summary>One repeating game timer with guarded actual proximity. Pause and export use the existing graph lifecycle.</summary>
    internal Guid InsertEncounterContact(ForgeSceneManifest scene,EncounterContactSettings settings)
    {
        if(!settings.SourcesAvailable(scene,Document)||!_sceneEntities.Contains(settings.Npc)||!_sceneEntities.Contains(settings.Player))
            throw EncounterContactSettings.Unavailable();
        var next=CreateIsolatedDraft();double y=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        if(y>99500)throw EncounterContactSettings.Unavailable();
        Guid timer=next.AddNode(GraphNodeTypes.Timer,40,y);next.SetProperties(timer,"",null,settings.IntervalTicks,repeat:true);
        Guid end=next.AddNode(GraphNodeTypes.End,1700,y+160);Guid prior=timer;string output="out";int column=1;
        void Guard(string key,string op,int amount)
        {
            if(key.Length==0)return;
            Guid node=next.AddNode(GraphNodeTypes.BranchSessionInt,40+column++*290,y);
            next.SetProperties(node,key,null,amount,sessionOperation:op);
            next.Connect(prior,output,node);next.Connect(node,"false",end);prior=node;output="true";
        }
        Guard(SceneNpcHealth2D.Read(scene.Entities.Single(e=>e.Id==settings.Npc)).HasValue?SceneNpcHealth2D.LatchKey(settings.Npc):"","eq",0);
        Guard(settings.ActivationKey,"ne",0);Guard(settings.StateKey,"eq",1);
        Guid distance=next.AddNode(GraphNodeTypes.BranchDistance2D,40+column++*290,y);
        next.SetProperties(distance,"",settings.Npc,settings.Radius,otherEntity:settings.Player);
        next.Connect(prior,output,distance);next.Connect(distance,"false",end);
        prior=distance;output="true";
        if(settings.CheckObstacles)
        {
            var filter=EncounterContactSettings.ObstacleFilter(scene,settings.Player)??throw EncounterContactSettings.Unavailable();
            Guid ray=next.AddNode(GraphNodeTypes.BranchRay2D,40+column++*290,y);
            next.SetProperties(ray,"",settings.Player,filter.Layer,visible:false,secondaryValue:filter.CollidesWith,otherEntity:settings.Npc,rayCoincidentClear:true);
            next.Connect(prior,output,ray);next.Connect(ray,"true",end);prior=ray;output="false";
        }
        Guid damage=next.AddNode(GraphNodeTypes.ChangeHealth,40+column*290,y);
        next.SetProperties(damage,"",null,-settings.Damage);next.Connect(prior,output,damage);next.Connect(damage,"out",end);
        if(next.NotesEditable)next.SetNodeNote(timer,settings.CheckObstacles?
            ProjectItems.L("Игровой контакт NPC: близость и физические преграды по слою и маске игрока, без зон.","NPC gameplay contact: proximity and physical obstacles using the player's layer/mask, without sensors."):
            ProjectItems.L("Игровой контакт NPC: точное расстояние, интервал и здоровье игрока. Стены отдельно не проверяются.",
            "NPC gameplay contact: exact distance, interval and player health. Walls are not checked separately."));
        _=next.Compile();Change(next.Document);return timer;
    }
}
