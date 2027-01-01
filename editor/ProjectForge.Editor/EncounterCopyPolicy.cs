namespace ProjectForge.Editor;

/// <summary>Independent object copies must not publish the source NPC's private state into its shared key.
/// Explicit activation inputs remain shared. Whole-scene copies preserve their graph-local semantic links.</summary>
internal static class EncounterCopyPolicy
{
    internal static bool HasOutput(ForgeSceneEntity entity)=>SceneDecorBehaviour.Read(entity) is {Mode:"encounter",StateKey.Length:>0};

    /// <summary>Clear the output only on independently materialized objects; linked groups keep their baseline and use runtime conflict protection.</summary>
    internal static ForgeSceneEntity IndependentCopy(ForgeSceneEntity copy)
    {
        if(copy.PrefabInstance is not null||SceneDecorBehaviour.Read(copy) is not {Mode:"encounter",StateKey.Length:>0} settings)
            return copy;
        var replacement=(settings with{StateKey=""}).Write(copy).Components.Single(c=>c.TypeId==SceneDecorBehaviour.TypeId);
        return copy with{Components=copy.Components.Select(c=>c.TypeId==SceneDecorBehaviour.TypeId?replacement:c).ToArray()};
    }

    /// <summary>For a verified first same-scene cut/paste, retain an output only when the copied group and remaining
    /// scene have no other known built-in writer of that key. Include disabled authors conservatively.</summary>
    internal static bool CanPreserveCutOutput(IEnumerable<ForgeSceneEntity> sources,IEnumerable<ForgeSceneEntity> remaining)
    {
        var copied=sources.Select(SceneDecorBehaviour.Read).OfType<SceneDecorBehaviour>().ToArray();
        var conflicts=ConflictingOutputs(copied.Concat(remaining.Select(SceneDecorBehaviour.Read).OfType<SceneDecorBehaviour>()));
        return !copied.Any(settings=>settings.Mode=="encounter"&&conflicts.Contains(settings.StateKey));
    }

    /// <summary>Known active writers of an encounter output, including the rotation behaviour's writable speed and angle.
    /// The caller supplies only actually eligible built-in instances. Conflicting encounter outputs are all suppressed.</summary>
    internal static HashSet<string> ConflictingOutputs(IEnumerable<SceneDecorBehaviour> settings,IEnumerable<string>? graphWriters=null)
    {
        var writers=new Dictionary<string,int>(StringComparer.Ordinal);
        void Count(string key){if(key.Length!=0)writers[key]=writers.GetValueOrDefault(key)+1;}
        foreach(var key in graphWriters??[])Count(key);
        foreach(var value in settings)
        {
            if(value.Mode=="encounter")Count(value.StateKey);
            else if(value.Mode=="session_rotate"){Count(value.SpeedKey);Count(value.AngleKey);}
        }
        return writers.Where(pair=>pair.Value>1).Select(pair=>pair.Key).ToHashSet(StringComparer.Ordinal);
    }
}
