using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One explicit, scene-local dialogue input and its near-zone prompt; no shared state or arbitrary key replacement.</summary>
internal sealed record DialogueInteractionSettings(string Key,string NearText)
{
    internal static string DefaultText(string key)=>EditorLocalization.Format("DialogueInteractionDefaultPrompt",key);

    /// <summary>Keep dialogue choice/reset keys reserved and offer only simple letters/digits supported by the runtime.</summary>
    internal static bool IsInteractionKey(string key)=>key.Length==1&&char.IsAsciiLetterOrDigit(key[0])&&key is not ("1" or "2" or "R")&&GraphInputKeys.IsSupported(key);
    internal static string[] StarterKeys()=>GraphInputKeys.All.Where(k=>IsInteractionKey(k)&&!SceneMovementKeys.Default.Contains(k,StringComparison.Ordinal)).ToArray();

    /// <summary>Use the exact current graph and movement bindings; the existing owned interaction key alone may be rebound.</summary>
    internal static string[] AvailableKeys(ForgeSceneManifest scene,GraphDocument graph,Guid? ownedEntry=null)
    {
        var withoutOwned=ownedEntry.HasValue?graph with{Nodes=graph.Nodes.Where(n=>n.Id!=ownedEntry.Value).ToArray()}:graph;
        return ConsumableRecipeSettings.AvailableKeys(scene,withoutOwned).Where(IsInteractionKey).ToArray();
    }
    internal bool IsValid(ForgeSceneManifest scene,DialogueTextShape shape)=>
        shape.Topology.Zone is Guid zone&&DialogueProximitySettings.Zones(scene,shape.Source,shape.Topology.ZoneEnter,shape.Topology.ZoneExit).Any(e=>e.Id==zone)&&
        AvailableKeys(scene,shape.Source,shape.Topology.InteractionEntry).Contains(Key,StringComparer.Ordinal)&&
        new DialogueGraphText(NearText,"1","2","_","_","_","_").IsValid;

    internal static DialogueInteractionSettings? Current(DialogueTextShape shape)=>shape.Topology.InteractionKey is string key&&shape.Initial.Near is string near?new(key,near):null;
}
