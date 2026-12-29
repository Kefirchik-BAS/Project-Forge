using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One common pickup configuration for a bounded explicit set of independent persistent item identities.</summary>
internal sealed record CollectibleGroupSettings(Guid[] Entities,CollectibleScriptSettings Item)
{
    internal const int MaximumItems=16;
    internal bool IsValid=>Entities is {Length:>=2 and <=MaximumItems}&&Entities.All(id=>id!=Guid.Empty)&&Entities.Distinct().Count()==Entities.Length&&Item is {IsValid:true,Capacity:null};

    /// <summary>Eligible sprite triggers without authored entry/visibility or reserved pickup flag conflicts.</summary>
    internal static ForgeSceneEntity[] AvailableEntities(ForgeSceneManifest scene,GraphDocument document)
    {
        Guid? actor=ScenePlayer.Read(scene).Id;
        var occupied=document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.SetVisible)
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).OfType<Guid>().ToHashSet();
        var reserved=SceneSessionKeyCatalog.Collect(document,SceneHud.Read(scene),scene.Entities)
            .Where(k=>k.GraphReads>0||k.GraphWrites>0||k.BehaviourWrites>0).Select(k=>k.Key).ToHashSet(StringComparer.Ordinal);
        return scene.Entities.Where(e=>e.Id!=actor&&CollectibleScriptSettings.SupportsEntity(e)&&!occupied.Contains(e.Id)&&!reserved.Contains(CollectibleScriptSettings.FlagKey(e.Id)))
            .OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }

    /// <summary>Validate both the exact selected identities and the common recipe before private construction.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument document)=>
        IsValid&&Entities.All(AvailableEntities(scene,document).Select(e=>e.Id).ToHashSet().Contains);
}
