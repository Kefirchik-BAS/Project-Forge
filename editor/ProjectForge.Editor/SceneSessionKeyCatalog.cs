using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Counts literal authored references in one scene, not live values or arbitrary C# code.</summary>
internal sealed record SceneSessionKeyUsage(string Key, int GraphReads=0, int GraphWrites=0, int HudReads=0,
    int BehaviourReads=0, int BehaviourWrites=0,int? InitialValue=null)
{
    // Display metadata only: saved data and all lookups continue to use Key exactly.
    internal string? Caption { get; init; }
    internal string DisplayCaption=>string.IsNullOrEmpty(Caption)?Key:Caption+" ("+Key+")";
}

/// <summary>One literal authored occurrence; an Int command that reads and writes is one site with both flags.</summary>
internal sealed record SceneSessionKeySite(string Key,Guid Id,string Kind,string Label,bool Reads,bool Writes);

internal static class SceneSessionKeyCatalog
{
    private static string SafeLabel(string value)=>new(value.Take(160).Select(ch=>char.IsControl(ch)||
        char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format?' ':ch).ToArray());
    /// <summary>Separate watcher-only options; private latches never enter the public key census.</summary>
    internal static SceneSessionKeyUsage[] DestructionEvents(ForgeSceneManifest scene)
    {
        var targets=ProjectService.GraphDestructionTargets(scene);
        return scene.Entities.Where(e=>targets.Contains(e.Id))
            .OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Id)
            .Select(e=>new SceneSessionKeyUsage(SceneBreakable2D.LatchKey(e.Id))
            {
                Caption=(SceneNpcHealth2D.Read(e).HasValue?ProjectItems.L("NPC побеждён","NPC defeated"):ProjectItems.L("Разрушен","Destroyed"))+" · "+SafeLabel(e.Name)+" ["+e.Id.ToString("N")[..8]+"]"
            }).ToArray();
    }
    /// <summary>Find keys already controlled by known graph or built-in behaviour writers in this scene.</summary>
    internal static HashSet<string> WrittenKeys(ForgeSceneManifest scene,GraphDocument? graph)=>
        Collect(graph,SceneHud.Read(scene),scene.Entities).Where(x=>x.GraphWrites>0||x.BehaviourWrites>0)
            .Select(x=>x.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Merge authored global initial values with scene references without inventing a graph writer.</summary>
    internal static SceneSessionKeyUsage[] WithDefaults(SceneSessionKeyUsage[] usages,ForgeSessionDefault[]? defaults,ForgeItemDefinition[]? items=null)
    {
        var publicUsages=usages.Where(u=>!SceneBreakable2D.IsLatchKey(u.Key)).ToArray();
        if(defaults is not {Length:>0}&&items is not {Length:>0})return publicUsages;
        var rows=publicUsages.ToDictionary(u=>u.Key,StringComparer.Ordinal);
        foreach(var value in defaults??[])
            if(!SceneBreakable2D.IsLatchKey(value.Key))rows[value.Key]=(rows.GetValueOrDefault(value.Key)??new(value.Key)) with{InitialValue=value.Value};
        foreach(var item in items??[])
            if(rows.TryGetValue(item.QuantityKey,out var usage)&&usage.Caption is null)
                rows[item.QuantityKey]=usage with{Caption=SafeLabel(item.Name)};
        return rows.Values.OrderBy(u=>u.Key,StringComparer.Ordinal).ToArray();
    }

    /// <summary>Collect exact case-sensitive names from graph nodes (including local functions), HUD and known behaviours.</summary>
    internal static SceneSessionKeyUsage[] Collect(GraphDocument? graph, HudDocument hud, IEnumerable<ForgeSceneEntity> entities, Action<SceneSessionKeySite>? onSite=null)
    {
        var keys = new Dictionary<string, SceneSessionKeyUsage>(StringComparer.Ordinal);
        void Add(string? key, Func<SceneSessionKeyUsage, SceneSessionKeyUsage> update)
        {
            if (!GraphSessionState.IsValidKey(key)||SceneBreakable2D.IsLatchKey(key)) return;
            keys[key!] = update(keys.GetValueOrDefault(key!) ?? new(key!));
        }
        foreach (var node in graph?.Nodes ?? [])
        {
            if (node is null || !(GraphNodeTypes.IsSession(node.NodeTypeId) || GraphNodeTypes.IsSessionDirect(node.NodeTypeId) || node.NodeTypeId==GraphNodeTypes.SessionIntChanged) ||
                !node.Properties.TryGetValue("key", out var key) || key.ValueKind != JsonValueKind.String) continue;
            string? name=key.GetString();
            if(!GraphSessionState.IsValidKey(name)||SceneBreakable2D.IsLatchKey(name))continue;
            if(node.NodeTypeId==GraphNodeTypes.SessionIntChanged&&!GraphNodeTypes.IsSessionWatchKey(name))continue;
            if (node.NodeTypeId is GraphNodeTypes.LoadSessionInt or GraphNodeTypes.BranchSessionInt or GraphNodeTypes.SessionIntChanged)
            {
                Add(name, u => u with { GraphReads=u.GraphReads+1 });
                onSite?.Invoke(new(name!,node.Id,"SharedKeySiteGraph",node.NodeTypeId,true,false));
            }
            else if (node.NodeTypeId == GraphNodeTypes.CommandSessionInt)
            {
                if (!node.Properties.TryGetValue("operation",out var operation) || operation.ValueKind != JsonValueKind.String ||
                    !GraphNodeTypes.IsSessionOperation(node.NodeTypeId,operation.GetString())) continue;
                bool reads=operation.GetString()!="set";
                Add(name, u => u with { GraphWrites=u.GraphWrites+1, GraphReads=u.GraphReads+(reads?1:0) });
                onSite?.Invoke(new(name!,node.Id,"SharedKeySiteGraph",node.NodeTypeId+" · "+operation.GetString(),reads,true));
            }
            else
            {
                Add(name, u => u with { GraphWrites=u.GraphWrites+1 });
                onSite?.Invoke(new(name!,node.Id,"SharedKeySiteGraph",node.NodeTypeId,false,true));
            }
        }
        foreach (var element in hud.Texts.Concat(hud.Meters))
            if (element.Binding is { Source:HudValueSource.SessionInt } binding && GraphSessionState.IsValidKey(binding.SessionKey)&&!SceneBreakable2D.IsLatchKey(binding.SessionKey))
            {
                Add(binding.SessionKey, u => u with { HudReads=u.HudReads+1 });
                onSite?.Invoke(new(binding.SessionKey!,element.Id,element is HudMeter?"SharedKeySiteMeter":"SharedKeySiteText",
                    SafeLabel(element.Text),true,false));
            }
        foreach(var element in hud.Texts)
            if(GraphSessionState.IsValidKey(element.StateGateKey))
            {
                Add(element.StateGateKey,u=>u with{HudReads=u.HudReads+1});
                onSite?.Invoke(new(element.StateGateKey!,element.Id,"SharedKeySiteText",SafeLabel(element.Text),true,false));
            }
        var sceneEntities=entities.ToArray();
        var duplicateNames=sceneEntities.Where(e=>SceneBreakable2D.Read(e).HasValue||SceneNpcHealth2D.Read(e).HasValue)
            .GroupBy(e=>SafeLabel(e.Name),StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in sceneEntities)
        {
            if(SceneBreakable2D.Read(entity).HasValue||SceneNpcHealth2D.Read(entity).HasValue)
            {
                string damage=SceneBreakable2D.DamageKey(entity.Id);
                string name=SafeLabel(entity.Name);
                if(duplicateNames.Contains(name)||string.IsNullOrWhiteSpace(name))name+=" ["+entity.Id.ToString("N")[..8]+"]";
                Add(damage,u=>u with{BehaviourReads=u.BehaviourReads+1,Caption=(SceneNpcHealth2D.Read(entity).HasValue?ProjectItems.L("Урон NPC","NPC damage"):ProjectItems.L("Урон","Damage"))+" · "+name});
                onSite?.Invoke(new(damage,entity.Id,"SharedKeySiteBehaviour",SafeLabel(entity.Name)+" · "+
                    SceneBreakable2D.L("накопленный урон","accumulated damage"),true,false));
            }
            var settings=SceneDecorBehaviour.Read(entity);
            if (settings is { Mode:"session_rotate" } behaviour)
            {
                Add(behaviour.SpeedKey, u => u with { BehaviourReads=u.BehaviourReads+1,BehaviourWrites=u.BehaviourWrites+1 });
                Add(behaviour.AngleKey, u => u with { BehaviourWrites=u.BehaviourWrites+1 });
                if(onSite is not null)
                {
                    if(GraphSessionState.IsValidKey(behaviour.SpeedKey))
                        onSite(new(behaviour.SpeedKey!,entity.Id,"SharedKeySiteBehaviour",SafeLabel(entity.Name)+" · speed_key",true,true));
                    if(GraphSessionState.IsValidKey(behaviour.AngleKey))
                        onSite(new(behaviour.AngleKey!,entity.Id,"SharedKeySiteBehaviour",SafeLabel(entity.Name)+" · angle_key",false,true));
                }
            }
            else if(settings is {Mode:"encounter"} encounter)
            {
                if(GraphNodeTypes.IsSessionWatchKey(encounter.ActivationKey))
                {
                    Add(encounter.ActivationKey,u=>u with{BehaviourReads=u.BehaviourReads+1});
                    onSite?.Invoke(new(encounter.ActivationKey,entity.Id,"SharedKeySiteBehaviour",SafeLabel(entity.Name)+" · activation_key",true,false));
                }
                if(GraphNodeTypes.IsSessionWatchKey(encounter.StateKey))
                {
                    Add(encounter.StateKey,u=>u with{BehaviourWrites=u.BehaviourWrites+1});
                    onSite?.Invoke(new(encounter.StateKey,entity.Id,"SharedKeySiteBehaviour",SafeLabel(entity.Name)+" · state_key",false,true));
                }
            }
        }
        return keys.Values.OrderBy(u=>u.Key,StringComparer.Ordinal).ToArray();
    }
}
