using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One no-code objective from a bounded pickup group, independent finish and optional status caption.</summary>
internal sealed record CollectionObjectiveSettings(CollectibleGroupSettings Group,Guid Exit,int Threshold,string BlockMessage,MissionHudRecipeSettings? Mission)
{
    internal ObjectiveGateSettings Gate=>new(Group.Item.CounterKey,Threshold,BlockMessage,ObjectiveGateAction.Win);
    internal bool IsValid=>Group.IsValid&&Exit!=Guid.Empty&&!Group.Entities.Contains(Exit)&&Gate.IsValid&&Threshold<=Group.Entities.Length*Group.Item.Amount&&
        (Mission is null||Mission.IsValid&&Mission.CounterKey==Group.Item.CounterKey&&Mission.Threshold==Threshold&&Mission.ProgressCounterKey is null);
    /// <summary>Only unused passive triggers, independent from the actor and selected pickups.</summary>
    internal static ForgeSceneEntity[] AvailableExits(ForgeSceneManifest scene,GraphDocument doc)
    {
        Guid? actor=ScenePlayer.Read(scene).Id;
        var occupied=doc.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SetVisible)
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).OfType<Guid>().ToHashSet();
        return scene.Entities.Where(e=>e.Id!=actor&&ObjectiveGateSettings.SupportsEntity(e)&&!occupied.Contains(e.Id))
            .OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument doc)=>IsValid&&Group.SourcesAvailable(scene,doc)&&
        AvailableExits(scene,doc).Any(e=>e.Id==Exit)&&(Mission is null||Mission.TargetAvailable(scene,doc));
}
