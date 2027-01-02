using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One NPC's ordinary activation value is derived from a shared faction/reputation value.</summary>
internal sealed record NpcRelationshipSettings(Guid Npc,string Reputation,string Activation,string Operation,int Threshold)
{
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static string Output(ForgeSceneEntity npc)=>SceneDecorBehaviour.Read(npc) is {ActivationKey.Length:>0} movement?
        movement.ActivationKey:"Npc.Active."+npc.Id.ToString("N");
    internal bool IsValid=>Npc!=Guid.Empty&&CollectibleScriptSettings.IsCounterKey(Reputation)&&CollectibleScriptSettings.IsCounterKey(Activation)&&
        Reputation!=Activation&&Operation is "ge" or "lt"&&Threshold is >=-1_000_000 and <=1_000_000;
    internal static string[] Choices(ProjectSharedKeyReport report,ForgeSceneEntity npc)=>report.Rows
        .Where(r=>r.ItemName is null&&r.Key!=Output(npc)&&r.Key!=SceneDecorBehaviour.Read(npc)?.StateKey&&
            !r.Key.StartsWith("Npc.Active.",StringComparison.OrdinalIgnoreCase)&&CollectibleScriptSettings.IsCounterKey(r.Key)&&
            r.References.All(reference=>reference.Usage.BehaviourReads==0&&reference.Usage.BehaviourWrites==0))
        .Select(r=>r.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    /// <summary>A generated watcher is recognized from its actual shared-key branch and activation assignments.</summary>
    internal static Guid? Existing(GraphDocument? graph,ForgeSceneEntity npc)
    {
        if(graph is null||SceneDecorBehaviour.Read(npc) is not {ActivationKey.Length:>0} movement)return null;
        var nodes=graph.Nodes.ToDictionary(n=>n.Id);
        GraphNode? Next(GraphNode n,string p)=>graph.Connections.FirstOrDefault(e=>e.FromNodeId==n.Id&&e.FromPortId==p) is {} edge?
            nodes.GetValueOrDefault(edge.ToNodeId):null;
        bool Write(GraphNode? node,int value)=>node is {NodeTypeId:GraphNodeTypes.CommandSessionInt}&&
            SceneGraphDraft.ReadValue(node,"operation")=="set"&&SceneGraphDraft.ReadValue(node,"key")==movement.ActivationKey&&
            SceneGraphDraft.ReadValue(node,"value")==value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var matches=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&Next(n,"out") is {NodeTypeId:GraphNodeTypes.BranchSessionInt} gate&&
            SceneGraphDraft.ReadValue(gate,"key")==SceneGraphDraft.ReadValue(n,"key")&&
            SceneGraphDraft.ReadValue(gate,"operation") is "ge" or "lt"&&Write(Next(gate,"true"),1)&&Write(Next(gate,"false"),0)).ToArray();
        return matches.Length==1?matches[0].Id:null;
    }
    /// <summary>Only augment the exact existing generated contact: one timer, optional state gate, exact player,
    /// damage and a private terminal. Other proximity rules must be composed explicitly in the graph.</summary>
    internal static bool TryContact(GraphDocument graph,Guid entry,Guid npc,Guid player,string state,out Guid first,out Guid terminal,string activation="",bool healthy=false)
    {
        first=Guid.Empty;terminal=Guid.Empty;var nodes=graph.Nodes.ToDictionary(n=>n.Id);
        GraphNode? Next(GraphNode n,string p)=>graph.Connections.FirstOrDefault(e=>e.FromNodeId==n.Id&&e.FromPortId==p) is {} edge?nodes.GetValueOrDefault(edge.ToNodeId):null;
        if(!nodes.TryGetValue(entry,out var timer)||timer.NodeTypeId!=GraphNodeTypes.Timer||timer.Properties.Count!=2||
            !timer.Properties.TryGetValue("repeat",out var repeat)||repeat.ValueKind!=System.Text.Json.JsonValueKind.True||
            !timer.Properties.TryGetValue("interval_ticks",out var interval)||interval.ValueKind!=System.Text.Json.JsonValueKind.Number||!interval.TryGetInt32(out int ticks)||ticks is <12 or >600||Next(timer,"out") is not {} node)return false;
        first=node.Id;var expected=new HashSet<(string Key,string Op,string Value)>();
        if(state.Length>0)expected.Add((state,"eq","1"));
        if(activation.Length>0)expected.Add((activation,"ne","0"));
        if(healthy)expected.Add((SceneNpcHealth2D.LatchKey(npc),"eq","0"));
        var route=new HashSet<Guid>{timer.Id};var gates=new List<GraphNode>();
        while(node.NodeTypeId==GraphNodeTypes.BranchSessionInt)
        {
            if(node.Properties.Count!=3||!expected.Remove((SceneGraphDraft.ReadValue(node,"key"),SceneGraphDraft.ReadValue(node,"operation"),SceneGraphDraft.ReadValue(node,"value")))||!route.Add(node.Id)||Next(node,"true") is not {} then)return false;
            gates.Add(node);node=then;
        }
        if(expected.Count!=0||node.NodeTypeId!=GraphNodeTypes.BranchDistance2D||node.Properties.Count!=3||SceneGraphDraft.ReadId(node,"entity_id")!=npc||SceneGraphDraft.ReadId(node,"other_entity_id")!=player||
            Next(node,"false") is not {NodeTypeId:GraphNodeTypes.End} end||end.Properties.Count!=0||Next(node,"true") is not {} action)return false;
        int rayEdges=0;
        if(action.NodeTypeId==GraphNodeTypes.BranchRay2D)
        {
            if(!EncounterContactSettings.IsObstacleGuard(action,player,npc)||Next(action,"true")?.Id!=end.Id||
                Next(action,"false") is not {} effectAfterRay||!route.Add(action.Id))return false;
            rayEdges=2;action=effectAfterRay;
        }
        if(action.NodeTypeId!=GraphNodeTypes.ChangeHealth||action.Properties.Count!=1||!int.TryParse(SceneGraphDraft.ReadValue(action,"value"),out int amount)||amount is <-100 or >-1||
            Next(action,"out")?.Id!=end.Id||gates.Any(g=>Next(g,"false")?.Id!=end.Id))return false;
        if(!route.Add(node.Id)||!route.Add(action.Id)||!route.Add(end.Id)||graph.Connections.Any(e=>route.Contains(e.ToNodeId)!=route.Contains(e.FromNodeId)))return false;
        if(graph.Connections.Count(e=>route.Contains(e.FromNodeId))!=4+2*gates.Count+rayEdges)return false;
        terminal=end.Id;return true;
    }
    internal static string? Reason(ForgeSceneManifest scene,ForgeSceneEntity npc,GraphDocument? graph,ProjectSharedKeyReport report)
    {
        if(ScenePlayer.Read(scene).Id is not Guid player||!scene.Entities.Any(e=>e.Id==player&&e.Enabled&&SceneBox2D.Read(e) is {IsTrigger:false}))
            return L("Сначала создайте игрока с обычным коллайдером.","Create a player with a solid collider first.");
        if(!npc.Enabled||npc.PrefabInstance is not null||npc.Id==player||SceneBox2D.Read(npc) is not null||
            ScenePrimitives3D.Read(scene).Length!=0||SceneDecorBehaviour.Read(npc) is not {Mode:"encounter",IsValid:true} movement)
            return L("Сначала настройте отдельного активного NPC.","Configure an active standalone NPC first.");
        if(report.Incomplete)return L("Ссылки на параметры проекта проверены не полностью.","Project value references are incomplete.");
        if(Existing(graph,npc).HasValue)return L("Связь уже настроена, откройте её граф.","Relationship already configured; open its graph.");
        string output=Output(npc);
        if(output==movement.StateKey||!CollectibleScriptSettings.IsCounterKey(output))return L("Ключ активности несовместим.","Activation key is incompatible.");
        var row=report.Rows.SingleOrDefault(r=>r.Key==output);
        if(movement.ActivationKey.Length==0?row is not null:row is null||row.ItemName is not null||
            row.References.Any(r=>r.SceneId!=scene.SceneId||r.Usage.BehaviourWrites!=0||r.Usage.GraphWrites!=0)||
            row.References.Sum(r=>r.Usage.BehaviourReads)!=1)
            return L("Ключ активности уже используется другим объектом или изменяется правилами.","Activation value is used by another object or written by rules.");
        if(Choices(report,npc).Length==0)return L("Создайте общий числовой параметр репутации в начальных параметрах проекта.",
            "Create a shared numeric reputation value in project initial values.");
        if(graph?.Events.Length>=64||report.Rows.Length+(row is null?1:0)>GraphSessionState.MaxKeys)
            return L("Достигнут предел событий или общих параметров.","Event or shared-value limit reached.");
        // If a generated contact exists without activation guard, it may be extended in the same graph draft.
        // Do not guess the meaning of arbitrary manual proximity logic.
        if(movement.ActivationKey.Length==0&&graph is not null&&graph.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.BranchDistance2D&&
            SceneGraphDraft.ReadId(n,"entity_id")==npc.Id))
        {
            var contacts=EncounterContactSettings.Existing(graph).Where(c=>c.Npc==npc.Id).ToArray();
            if(contacts.Length!=1||graph.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.BranchDistance2D&&SceneGraphDraft.ReadId(n,"entity_id")==npc.Id)!=1||
                !TryContact(graph,contacts[0].Entry,npc.Id,player,movement.StateKey,out _,out _,healthy:SceneNpcHealth2D.Read(npc).HasValue))
            return L("Обнаружена вручную изменённая логика близости. Настройте её условие активности в графе.",
                "Customized proximity logic found. Set its activation condition in the graph.");
        }
        return null;
    }
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? graph,ProjectSharedKeyReport report)=>
        IsValid&&scene.Entities.SingleOrDefault(e=>e.Id==Npc) is {} npc&&Activation==Output(npc)&&
        Reason(scene,npc,graph,report) is null&&Choices(report,npc).Contains(Reputation,StringComparer.Ordinal);
    internal static InvalidOperationException Unavailable()=>new(L("Настройка отношения NPC недоступна.","NPC relationship setup is unavailable."));
}
internal sealed record NpcRelationshipPlan(ForgeSceneManifest Scene,NpcRelationshipSettings Settings,bool AddedActivation);
internal static class NpcRelationshipAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry,string Activation);
    internal static NpcRelationshipPlan Create(ForgeSceneManifest scene,NpcRelationshipSettings settings,GraphDocument? graph,ProjectSharedKeyReport report)
    {
        if(!settings.SourcesAvailable(scene,graph,report))throw NpcRelationshipSettings.Unavailable();
        var npc=scene.Entities.Single(e=>e.Id==settings.Npc);var movement=SceneDecorBehaviour.Read(npc)??throw NpcRelationshipSettings.Unavailable();
        var updated=(movement with{ActivationKey=settings.Activation}).Write(npc);
        var entities=scene.Entities.Select(e=>e.Id==npc.Id?updated:e).ToArray();ProjectService.ValidateLinkedPrefabScene(entities);
        return new(scene with{Entities=entities},settings,movement.ActivationKey.Length==0);
    }
    internal static Prepared Prepare(NpcRelationshipPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var scene=plan.Scene;var colliders=ProjectService.GraphColliderTargets(scene);var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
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
        var baseline=draft.Document;Guid entry=draft.InsertNpcRelationship(plan);_=draft.Compile();return new(draft,baseline,draft.Document,entry,plan.Settings.Activation);
    }
    /// <summary>Protect the new activation link from an undone or manually altered draft before scene publication.</summary>
    internal static void RequireActions(GraphDocument graph,Prepared prepared)
    {
        var old=prepared.Baseline.Nodes.Select(n=>n.Id).ToHashSet();
        var added=prepared.Expected.Nodes.Where(n=>!old.Contains(n.Id)).ToArray();var ids=added.Select(n=>n.Id).ToHashSet();
        var actual=graph.Nodes.ToDictionary(n=>n.Id);
        bool Writes(GraphNode n)=>(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&
            SceneGraphDraft.ReadValue(n,"key")==prepared.Activation;
        var expectedWriters=prepared.Expected.Nodes.Where(Writes).Select(n=>n.Id).ToHashSet();
        if(!expectedWriters.SetEquals(graph.Nodes.Where(Writes).Select(n=>n.Id))||added.Any(n=>!actual.TryGetValue(n.Id,out var current)||current.NodeTypeId!=n.NodeTypeId||
            current.Properties.Count!=n.Properties.Count||n.Properties.Any(p=>!current.Properties.TryGetValue(p.Key,out var value)||value.GetRawText()!=p.Value.GetRawText()))||
            !prepared.Expected.Connections.Where(e=>ids.Contains(e.FromNodeId)||ids.Contains(e.ToNodeId))
                .Select(e=>(e.FromNodeId,e.FromPortId,e.ToNodeId,e.ToPortId)).ToHashSet().SetEquals(
                    graph.Connections.Where(e=>ids.Contains(e.FromNodeId)||ids.Contains(e.ToNodeId))
                        .Select(e=>(e.FromNodeId,e.FromPortId,e.ToNodeId,e.ToPortId))))
            throw NpcRelationshipSettings.Unavailable();
    }
}
internal sealed partial class SceneGraphDraft
{
    /// <summary>Ordinary snapshot-safe graph: reevaluate on Start and observed changes. Existing Start continues unchanged.</summary>
    internal Guid InsertNpcRelationship(NpcRelationshipPlan plan)
    {
        var s=plan.Settings;
        if(!s.IsValid||!_sceneEntities.Contains(s.Npc)||plan.Scene.Entities.SingleOrDefault(e=>e.Id==s.Npc) is not {} npc||
            SceneDecorBehaviour.Read(npc) is not {Mode:"encounter"} movement||movement.ActivationKey!=s.Activation||
            Document.Events.Length>=64||Document.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&ReadValue(n,"key")==s.Activation))
            throw NpcRelationshipSettings.Unavailable();
        var next=CreateIsolatedDraft();double y=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        Guid Node(string type,int column,string text="",int value=0,string? op=null)
        {
            if(y>99000)throw NpcRelationshipSettings.Unavailable();
            Guid id=next.AddNode(type,40+column*290,y);
            if(type!=GraphNodeTypes.End)next.SetProperties(id,text,null,value,sessionOperation:op);
            return id;
        }
        void Connect(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Route(Guid entry,Guid done)
        {
            Guid branch=Node(GraphNodeTypes.BranchSessionInt,1,s.Reputation,s.Threshold,s.Operation);
            Guid on=Node(GraphNodeTypes.CommandSessionInt,2,s.Activation,1,"set");
            y+=140;Guid off=Node(GraphNodeTypes.CommandSessionInt,2,s.Activation,0,"set");y-=140;
            Connect(entry,"out",branch);Connect(branch,"true",on);Connect(branch,"false",off);Connect(on,"out",done);Connect(off,"out",done);y+=300;
        }
        Guid start=next.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var startEdge=next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out");
        // An optional terminal Start still receives the new route, with an explicit end.
        Guid prior=startEdge?.ToNodeId??Node(GraphNodeTypes.End,3);
        Route(start,prior);
        Guid watch=Node(GraphNodeTypes.SessionIntChanged,0,s.Reputation,op:"0");
        Guid end=Node(GraphNodeTypes.End,3);Route(watch,end);
        if(plan.AddedActivation)
        {
            var contacts=EncounterContactSettings.Existing(Document).Where(c=>c.Npc==s.Npc).ToArray();
            if(contacts.Length>1)throw NpcRelationshipSettings.Unavailable();
            if(contacts.Length==1)
            {
                Guid entry=contacts[0].Entry;
                if(ScenePlayer.Read(plan.Scene).Id is not Guid player||
                    !NpcRelationshipSettings.TryContact(Document,entry,s.Npc,player,movement.StateKey,out Guid first,out Guid contactEnd,healthy:SceneNpcHealth2D.Read(plan.Scene.Entities.Single(e=>e.Id==s.Npc)).HasValue))
                    throw NpcRelationshipSettings.Unavailable();
                Guid active=Node(GraphNodeTypes.BranchSessionInt,1,s.Activation,0,"ne");
                Connect(entry,"out",active);Connect(active,"true",first);Connect(active,"false",contactEnd);
            }
        }
        if(next.NotesEditable)next.SetNodeNote(watch,NpcRelationshipSettings.L("Репутация управляет активностью поведения NPC; обычные условия, без отдельной системы.",
            "Reputation controls NPC behaviour activation; ordinary graph conditions."));
        _=next.Compile();Change(next.Document);return watch;
    }
}
