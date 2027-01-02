using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid,SceneNpcHealth2D> _npcHealth=new();
    private readonly Dictionary<Guid,(Guid Binding,string StateKey)> _npcHealthBindings=new();

    /// <summary>Reserve the same bounded shared state as destruction, before startup graphs observe it.</summary>
    private void InitializeNpcHealth(ForgeSceneEntity[] entities,Guid? player,CompiledGraph? graph)
    {
        SceneNpcHealth2D.ValidateScene(entities,player);
        foreach(var e in entities)if(SceneNpcHealth2D.Read(e) is {} h)_npcHealth.Add(e.Id,h);
        if(_npcHealth.Count==0)return;
        var keys=SessionState.Inspect().ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        int required=0;
        foreach(var id in _npcHealth.Keys)
        {
            string damage=SceneNpcHealth2D.DamageKey(id),latch=SceneNpcHealth2D.LatchKey(id);
            if(!keys.ContainsKey(damage))required++;
            if(!keys.TryGetValue(latch,out int flag))required++;else if(flag is not (0 or 1))throw new InvalidDataException("Invalid NPC defeat state.");
            if(graph?.SessionWriteKeys.Contains(latch,StringComparer.OrdinalIgnoreCase)==true)throw new InvalidDataException("Private NPC defeat latch.");
        }
        if(keys.Count+required>GraphSessionState.MaxKeys)throw new InvalidDataException(ProjectItems.L("Недостаточно общих параметров для здоровья NPC.","Not enough shared values for NPC health."));
        foreach(var id in _npcHealth.Keys)
        {
            string damage=SceneNpcHealth2D.DamageKey(id),latch=SceneNpcHealth2D.LatchKey(id);
            if(!keys.ContainsKey(damage)&&!SessionState.TryWrite(damage,0)||!keys.ContainsKey(latch)&&!SessionState.TryWrite(latch,0))
                throw new InvalidDataException("NPC health initialization failed.");
        }
        SyncNpcHealth();
    }

    /// <summary>After committed graph transactions and fixed ticks, clamp damage and finalize defeat once.</summary>
    private void SyncNpcHealth()
    {
        foreach(var (id,health) in _npcHealth)
        {
            string damageKey=SceneNpcHealth2D.DamageKey(id),latch=SceneNpcHealth2D.LatchKey(id);
            int damage=SessionState.Read(damageKey);
            bool defeated=_brokenIds.Contains(id)||SessionState.Read(latch)==1||damage>=health.MaxHealth;
            int bounded=defeated?health.MaxHealth:Math.Clamp(damage,0,health.MaxHealth);
            if(damage!=bounded&&!SessionState.TryWrite(damageKey,bounded))throw new InvalidDataException("NPC damage normalization failed.");
            if(!defeated)continue;
            if(SessionState.Read(latch)!=1&&!SessionState.TryWrite(latch,1))throw new InvalidDataException("NPC defeat commit failed.");
            if(!_brokenIds.Add(id))continue;
            _hiddenVisuals.Add(id);
            if(_npcHealthBindings.TryGetValue(id,out var binding))
            {
                _behaviourRuntime?.SetEnabled(binding.Binding,false);
                if(binding.StateKey.Length!=0)SessionState.TryWrite(binding.StateKey,3);
            }
        }
    }
}
