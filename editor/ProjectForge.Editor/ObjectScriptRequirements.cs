using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One read-only requirement filter; it combines with purpose, event, source, favorites and compatibility.</summary>
internal enum ObjectScriptRequirementsFilter
{
    All, NoBindings, OtherObject, AnimationBindings, Keyboard, NoComponents,
    AnimationComponent, Particles, Light, FreeTransform, DynamicBody, AngularBody
}

internal sealed record ObjectScriptKeyRequirement(string Type,int Count);

/// <summary>Intrinsic detached script requirements, independent of any actual target or file identity.</summary>
internal sealed record ObjectScriptRequirements(GraphObjectScriptPackageFile.Components Components,
    GraphObjectScriptPairBindings.Slot[] PairSlots,GraphObjectScriptAnimationBindings.Slot[] AnimationSlots,
    ObjectScriptKeyRequirement[] Keys,string[] EventTypes,int EventCount,int NodeCount)
{
    internal static ObjectScriptRequirements Read(GraphDocument package)=>new(
        GraphObjectScriptPackageFile.RequiredComponents(package),GraphObjectScriptPairBindings.Read(package),
        GraphObjectScriptAnimationBindings.Read(package),package.Events.Where(e=>SceneGraphDraft.IsKeyEvent(e.EventTypeId))
            .GroupBy(e=>e.EventTypeId).Select(g=>new ObjectScriptKeyRequirement(g.Key,g.Count())).ToArray(),
        package.Events.Select(e=>e.EventTypeId).Distinct(StringComparer.Ordinal).ToArray(),package.Events.Length,package.Nodes.Length);

    internal bool HasBindings=>PairSlots.Length>0||AnimationSlots.Length>0||Keys.Length>0;

    internal static string Label(ObjectScriptRequirementsFilter filter)=>EditorLocalization.Get("ObjScriptRequirementFilter"+filter);

    /// <summary>Filter by actual package content, never by a title or a translated caption.</summary>
    internal bool Matches(ObjectScriptRequirementsFilter filter)=>filter switch
    {
        ObjectScriptRequirementsFilter.All=>true,
        ObjectScriptRequirementsFilter.NoBindings=>!HasBindings,
        ObjectScriptRequirementsFilter.OtherObject=>PairSlots.Length>0,
        ObjectScriptRequirementsFilter.AnimationBindings=>AnimationSlots.Length>0,
        ObjectScriptRequirementsFilter.Keyboard=>Keys.Length>0,
        ObjectScriptRequirementsFilter.NoComponents=>Components==GraphObjectScriptPackageFile.Components.None,
        ObjectScriptRequirementsFilter.AnimationComponent=>Components.HasFlag(GraphObjectScriptPackageFile.Components.Animation),
        ObjectScriptRequirementsFilter.Particles=>Components.HasFlag(GraphObjectScriptPackageFile.Components.Particles),
        ObjectScriptRequirementsFilter.Light=>Components.HasFlag(GraphObjectScriptPackageFile.Components.Light),
        ObjectScriptRequirementsFilter.FreeTransform=>Components.HasFlag(GraphObjectScriptPackageFile.Components.FreeTransform),
        ObjectScriptRequirementsFilter.DynamicBody=>Components.HasFlag(GraphObjectScriptPackageFile.Components.DynamicBody),
        ObjectScriptRequirementsFilter.AngularBody=>Components.HasFlag(GraphObjectScriptPackageFile.Components.AngularBody),
        _=>false
    };

    /// <summary>Polynomial augmenting-path matching of exact UUIDs. Report existence only, never choose or apply a mapping.
    /// Slots are already bounded by the validated portable package (32 pair / 64 animation); each candidate is visited
    /// once per augmentation and a path cannot recurse through the same candidate twice.</summary>
    internal static bool HasDistinctAssignments(IReadOnlyList<Guid[]> candidates)
    {
        if(candidates.Count==0)return true;
        if(candidates.Count>64||candidates.Any(options=>options.Length==0))return false;
        int[] order=Enumerable.Range(0,candidates.Count).OrderBy(i=>candidates[i].Length).ThenBy(i=>i).ToArray();
        var owners=new Dictionary<Guid,int>();
        bool Assign(int slot,HashSet<Guid> seen)
        {
            foreach(Guid id in candidates[slot])
            {
                if(!seen.Add(id))continue;
                if(!owners.TryGetValue(id,out int previous)||Assign(previous,seen))
                {owners[id]=slot;return true;}
            }
            return false;
        }
        foreach(int slot in order)
            if(!Assign(slot,new HashSet<Guid>()))return false;
        return true;
    }
}
