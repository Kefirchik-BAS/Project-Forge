using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One explicit, abstract 2D gameplay action against a prioritized list of authored objects.
/// No projectile, aiming, ray or weapon simulation; the only spatial test is live object distance.</summary>
internal sealed record PlayerObjectActionSettings(Guid Player,Guid[] Targets,int Radius,int Damage,string? Key,Guid? Button,
    ForgeItemDefinition? CostItem,int Cost)
{
    internal const int MaximumTargets=8;
    internal bool IsValid=>Player!=Guid.Empty&&Targets is {Length:>=1 and <=MaximumTargets}&&
        Targets.All(id=>id!=Guid.Empty&&id!=Player)&&Targets.Distinct().Count()==Targets.Length&&
        Radius is >=1 and <=500&&Damage is >=1 and <=1_000_000&&
        (Key is not null||Button.HasValue)&&(Key is null||GraphInputKeys.IsSupported(Key))&&
        (!Button.HasValue||Button.Value!=Guid.Empty)&&
        (CostItem is null?Cost==0:CostItem.Valid&&Cost is >=1 and <=1_000_000&&Cost<=(CostItem.Capacity??int.MaxValue)&&
            !CostItem.QuantityKey.StartsWith(SceneBreakable2D.DamagePrefix,StringComparison.OrdinalIgnoreCase));

    internal static ForgeSceneEntity[] EligibleTargets(ForgeSceneManifest scene)
    {
        Guid? player=ScenePlayer.Read(scene).Id;
        if(!player.HasValue||!ConsumableRecipeSettings.HasPlayer(scene)||ScenePrimitives3D.Read(scene).Length!=0)return [];
        return scene.Entities.Where(e=>e.Id!=player&&e.Enabled&&
            ((SceneNpcHealth2D.Read(e).HasValue&&SceneBreakable2D.Read(e) is null&&SceneNpcHealth2D.Eligible(scene.Entities,player,e))||
            (SceneBreakable2D.Read(e).HasValue&&SceneNpcHealth2D.Read(e) is null&&SceneBreakable2D.CanAttach(scene,e))))
            .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }
    internal static HudButton[] AvailableButtons(ForgeSceneManifest scene,GraphDocument? graph)=>
        QuestTurnInSettings.AvailableButtons(scene,graph).Where(b=>!b.DisabledAtStart).ToArray();

    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument? graph,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(!IsValid||ScenePlayer.Read(scene).Id!=Player||!ConsumableRecipeSettings.HasPlayer(scene)||
            !Targets.All(EligibleTargets(scene).Select(e=>e.Id).ToHashSet().Contains)||
            Targets.Any(id=>SceneBreakable2D.HasGraphJointReference(graph,id))||
            (CostItem is not null&&!items.Contains(CostItem))||
            (Key is not null&&!QuestTurnInSettings.AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal))||
            (Button.HasValue&&!AvailableButtons(scene,graph).Any(b=>b.Id==Button)))return false;
        int inputs=(Key is null?0:1)+(Button.HasValue?1:0);
        if(graph is not null&&(graph.Events.Length+inputs>GraphCompiler.MaxEvents||graph.Variables.Length>=GraphCompiler.MaxVariables))return false;
        return true;
    }
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Действие недоступно: проверьте игрока, список целей, свободный ввод, предмет и ограничения графа.",
        "Action unavailable: check the player, targets, free input, item and graph limits."));
}

internal static class PlayerObjectActionAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);
    internal static Prepared Prepare(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source,
        PlayerObjectActionSettings settings,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(!settings.SourcesAvailable(scene,source?.Document,items))throw PlayerObjectActionSettings.Unavailable();
        var draft=QuestJournalAuthoring.MakeDraft(scene,catalog,source);
        var baseline=draft.Document;
        Guid entry=draft.InsertPlayerObjectAction(scene,settings,items);
        _=draft.Compile();
        return new(draft,baseline,entry);
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>One isolated graph edit. Rejected targets fall through only to the next listed target;
    /// after a successful change there is no path to any other object. Resource consumption and damage
    /// commit together in the existing graph transaction.</summary>
    internal Guid InsertPlayerObjectAction(ForgeSceneManifest scene,PlayerObjectActionSettings settings,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(!settings.SourcesAvailable(scene,Document,items)||!_sceneEntities.Contains(settings.Player)||
            !settings.Targets.All(_sceneEntities.Contains)||settings.Button is Guid button&&!_sceneButtons.Contains(button))
            throw PlayerObjectActionSettings.Unavailable();
        var next=CreateIsolatedDraft();
        double y=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        if(y+settings.Targets.Length*430+360>100000)throw PlayerObjectActionSettings.Unavailable();
        string label=ProjectItems.L("Здоровье игрока для действия","Player action health"),name=label;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid health=next.AddVariable(name,0);
        Guid read=next.AddNode(GraphNodeTypes.ReadGameInt,330,y);next.SetProperties(read,"health",health,0);
        Guid alive=next.AddNode(GraphNodeTypes.BranchIntGt,620,y);next.SetProperties(alive,"",health,0);
        next.Connect(read,"out",alive);
        Guid end=next.AddNode(GraphNodeTypes.End,2700,y+settings.Targets.Length*430+140);
        next.Connect(alive,"false",end);
        Guid? focus=null;
        if(settings.Key is string key)
        {
            Guid entry=next.AddNode(GraphNodeTypes.KeyDown,40,y);next.SetProperties(entry,key,null,0);
            next.Connect(entry,"out",read);focus=entry;
        }
        if(settings.Button is Guid click)
        {
            Guid entry=next.AddNode(GraphNodeTypes.UiClick,40,y+(focus.HasValue?220:0));next.SetProperties(entry,"",click,0);
            next.Connect(entry,"out",read);focus??=entry;
        }
        Guid first=alive;string firstPort="true";
        Guid success=end;
        if(settings.CostItem is {} item)
        {
            Guid enough=Compare(item.QuantityKey,"ge",settings.Cost,910,y);
            next.Connect(alive,"true",enough);next.Connect(enough,"false",end);first=enough;
            success=Command(item.QuantityKey,"subtract",settings.Cost,2410,y+settings.Targets.Length*430+140);
            next.Connect(success,"out",end);
        }
        var entries=settings.Targets.Select((id,i)=>Compare(SceneBreakable2D.LatchKey(id),"eq",0,330,y+430*(i+1))).ToArray();
        next.Connect(first,firstPort,entries[0]);
        for(int i=0;i<settings.Targets.Length;i++)
        {
            Guid id=settings.Targets[i];
            double row=y+430*(i+1);
            Guid no=i+1<entries.Length?entries[i+1]:end;
            Guid latch=entries[i];next.Connect(latch,"false",no);
            string damage=SceneBreakable2D.DamageKey(id);
            Guid nonnegative=Compare(damage,"ge",0,620,row);
            next.Connect(latch,"true",nonnegative);next.Connect(nonnegative,"false",no);
            // Use the live destruction latch and a saturated accumulated value, never a stale authored maximum.
            // The engine applies the object's CURRENT durability/health after the transaction.
            Guid safe=Compare(damage,"lt",int.MaxValue,910,row);
            next.Connect(nonnegative,"true",safe);next.Connect(safe,"false",no);
            Guid near=next.AddNode(GraphNodeTypes.BranchDistance2D,1200,row);
            next.SetProperties(near,"",settings.Player,settings.Radius,otherEntity:id);
            next.Connect(safe,"true",near);next.Connect(near,"false",no);
            Guid add=Command(damage,"add",settings.Damage,1780,row);
            next.Connect(add,"out",success);
            Guid saturate=Compare(damage,"ge",int.MaxValue-settings.Damage,1490,row);
            Guid set=Command(damage,"set",int.MaxValue,1780,row+210);
            next.Connect(near,"true",saturate);next.Connect(saturate,"true",set);
            next.Connect(saturate,"false",add);next.Connect(set,"out",success);
        }
        Guid entryFocus=focus??throw PlayerObjectActionSettings.Unavailable();
        if(next.NotesEditable)next.SetNodeNote(entryFocus,ProjectItems.L(
            "Первый доступный объект по заданному порядку и фактическому расстоянию. Стены не проверяются. Повреждение накапливается до Int32.MaxValue; движок применяет текущую прочность или здоровье.",
            "First eligible object in the configured order by actual distance. Walls are not checked. Damage accumulates up to Int32.MaxValue; the engine applies current durability or health."));
        _=next.Compile();Change(next.Document);return entryFocus;

        Guid Compare(string key,string operation,int value,double x,double row)
        {
            Guid node=next.AddNode(GraphNodeTypes.BranchSessionInt,x,row);
            next.SetProperties(node,key,null,value,sessionOperation:operation);return node;
        }
        Guid Command(string key,string operation,int value,double x,double row)
        {
            Guid node=next.AddNode(GraphNodeTypes.CommandSessionInt,x,row);
            next.SetProperties(node,key,null,value,sessionOperation:operation);return node;
        }
    }
}
