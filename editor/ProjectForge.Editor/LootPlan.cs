using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>An exact existing item definition and quantity per award, with positive relative weight.</summary>
internal sealed record LootOffer(ForgeItemDefinition Item,int Amount,int Weight)
{
    internal int Capacity=>Item.Capacity??int.MaxValue;
    internal bool IsValid=>Item is {Valid:true}&&Amount is >=1 and <=1_000_000&&Amount<=Capacity&&Weight is >=1 and <=1_000_000;
}
internal sealed record LootSettings(LootOffer[] Offers,int EmptyWeight=0)
{
    internal const int MaximumOffers=8;
    internal bool IsValid=>EmptyWeight is >=0 and <=1_000_000&&Offers is {Length:>=1 and <=MaximumOffers}&&Offers.All(o=>o is {IsValid:true})&&
        Offers.Select(o=>o.Item.Id).Distinct().Count()==Offers.Length&&
        Offers.Select(o=>o.Item.QuantityKey).Distinct(StringComparer.Ordinal).Count()==Offers.Length&&
        Offers.Sum(o=>(long)o.Weight)+EmptyWeight<=1_000_000;
    internal int TotalWeight=>IsValid?Offers.Sum(o=>o.Weight)+EmptyWeight:0;
    internal bool SourcesAvailable(ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)=>
        IsValid&&!report.Incomplete&&Offers.All(o=>items.Contains(o.Item)&&report.Rows.Any(row=>row.Key==o.Item.QuantityKey));
}
/// <summary>Ordinary pickup or an automatic one-time reward following a persisted defeat/destruction.</summary>
internal sealed record LootPlan(ForgeSceneManifest Scene,Guid Owner,LootSettings Settings,bool AfterDefeat=false);

internal static class LootAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    internal static InvalidOperationException Unavailable()=>new(L("Случайная награда недоступна: нужен свободный предмет-триггер или объект с настроенным здоровьем/прочностью и корректные варианты.",
        "Random loot unavailable: use an unused pickup trigger or an object with configured health/durability and valid offers."));
    internal static bool IsDefeatSource(ForgeSceneEntity entity)=>entity.Enabled&&
        (SceneNpcHealth2D.Read(entity).HasValue||SceneBreakable2D.Read(entity).HasValue);
    internal static bool HasFlagReference(GraphDocument? graph,Guid owner)=>graph?.Nodes.Any(n=>
        n.Properties.ContainsKey("key")&&SceneGraphDraft.ReadValue(n,"key")==CollectibleScriptSettings.FlagKey(owner))==true;
    // Spread multiple object rewards across ticks. Retrying is bounded to roughly once per second.
    internal static int DefeatInterval(Guid owner)=>31+owner.ToByteArray()[0]%30;
    internal static string CapacityMessage=>L("Освободите место для любого возможного предмета.","Make room for every possible item first.");
    internal static LootPlan Create(ForgeSceneManifest scene,Guid owner,LootSettings settings)
    {
        if(!settings.IsValid||ScenePlayer.Read(scene).Id is not Guid player||player==owner||
            scene.Entities.SingleOrDefault(e=>e.Id==owner&&e.Enabled) is not {} entity||entity.PrefabInstance is not null)
            throw Unavailable();
        if(IsDefeatSource(entity))
        {
            if(!ProjectService.GraphDestructionTargets(scene).Contains(owner))throw Unavailable();
            return new(scene,owner,settings,true);
        }
        if(!CollectibleScriptSettings.SupportsEntity(entity)||!ProjectService.GraphColliderTargets(scene).Triggers.Contains(owner))
            throw Unavailable();
        return new(scene,owner,settings);
    }
    internal static Prepared Prepare(LootPlan plan,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        var scene=plan.Scene;var colliders=ProjectService.GraphColliderTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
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
        var baseline=draft.Document;Guid entry=draft.InsertLoot(plan);
        _=draft.Compile();return new(draft,baseline,entry);
    }

    /// <summary>Guard Save Together against undoing the loot route while retaining its newly authored object.</summary>
    internal static void RequireActions(GraphDocument document,LootPlan plan)
    {
        // The defeat version must retain its exact private latch, periodic retry and one-draw structure.
        if(plan.AfterDefeat)
        {
            var recognized=LootEdit.Recognize(plan.Scene,document,plan.Owner,plan.Settings.Offers.Select(o=>o.Item).ToArray());
            if(recognized is null||!recognized.Plan.AfterDefeat||recognized.Settings.EmptyWeight!=plan.Settings.EmptyWeight||
                !recognized.Settings.Offers.SequenceEqual(plan.Settings.Offers))throw Unavailable();
            return;
        }
        string flag=CollectibleScriptSettings.FlagKey(plan.Owner);
        var enter=document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==plan.Owner);
        var start=document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        if(enter is null||start is null)throw Unavailable();
        var nodes=document.Nodes.ToDictionary(n=>n.Id);var outgoing=document.Connections.ToLookup(e=>e.FromNodeId);
        GraphNode[] Reach(Guid entry)
        {
            var pending=new Queue<Guid>();var seen=new HashSet<Guid>();pending.Enqueue(entry);
            while(pending.TryDequeue(out var id))
                if(seen.Add(id))foreach(var edge in outgoing[id])pending.Enqueue(edge.ToNodeId);
            return seen.Where(nodes.ContainsKey).Select(id=>nodes[id]).ToArray();
        }
        var route=Reach(enter.Id);var startup=Reach(start.Id);
        static bool Literal(GraphNode node,int value)=>!node.Properties.ContainsKey("operand_variable_id")&&
            node.Properties.TryGetValue("value",out var number)&&number.ValueKind==System.Text.Json.JsonValueKind.Number&&
            number.TryGetInt32(out int actual)&&actual==value;
        static bool Shared(GraphNode node,string type,string key,string op,int amount)=>node.NodeTypeId==type&&
            SceneGraphDraft.ReadValue(node,"key")==key&&SceneGraphDraft.ReadValue(node,"operation")==op&&Literal(node,amount);
        bool Hide(GraphNode node)=>node.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(node,"entity_id")==plan.Owner&&
            node.Properties.TryGetValue("visible",out var state)&&state.ValueKind==System.Text.Json.JsonValueKind.False;
        if(!startup.Any(n=>Shared(n,GraphNodeTypes.BranchSessionInt,flag,"eq",1))||!startup.Any(Hide)||
            !route.Any(n=>Shared(n,GraphNodeTypes.BranchSessionInt,flag,"eq",0))||!route.Any(Hide)||
            route.Count(n=>n.NodeTypeId==GraphNodeTypes.RandomInt&&Literal(n,plan.Settings.TotalWeight))!=1||
            !route.Any(n=>Shared(n,GraphNodeTypes.CommandSessionInt,flag,"set",1))||
            plan.Settings.EmptyWeight>0&&(!route.Any(n=>n.NodeTypeId==GraphNodeTypes.BranchIntLt&&Literal(n,plan.Settings.TotalWeight-plan.Settings.EmptyWeight))||
                !route.Any(n=>n.NodeTypeId==GraphNodeTypes.Message&&SceneGraphDraft.ReadValue(n,"text")==L("Ничего не найдено.","Nothing found.")))||
            !plan.Settings.Offers.All(o=>route.Any(n=>Shared(n,GraphNodeTypes.BranchSessionInt,o.Item.QuantityKey,"ge",0))&&
                route.Any(n=>Shared(n,GraphNodeTypes.BranchSessionInt,o.Item.QuantityKey,"le",o.Capacity-o.Amount))&&
                route.Any(n=>Shared(n,GraphNodeTypes.CommandSessionInt,o.Item.QuantityKey,"add",o.Amount))))throw Unavailable();
    }
}
