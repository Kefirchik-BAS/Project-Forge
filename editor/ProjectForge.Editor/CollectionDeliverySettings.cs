using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One complete bounded collection, one-time delivery and optional two-key mission HUD.</summary>
internal sealed record CollectionDeliverySettings(CollectibleGroupSettings Group,Guid Receiver,QuestTurnInSettings Delivery,MissionHudRecipeSettings? Mission)
{
    internal bool IsValid=>Group.IsValid&&Receiver!=Guid.Empty&&!Group.Entities.Contains(Receiver)&&Delivery.IsValid&&!Delivery.Repeatable&&
        Delivery.Action is QuestTurnInAction.Stay or QuestTurnInAction.Win&&Delivery.CounterKey==Group.Item.CounterKey&&Delivery.Required<=Group.Entities.Length*Group.Item.Amount&&
        (Mission is null||Mission.IsValid&&Mission.CounterKey==Delivery.CompletionKey&&Mission.Threshold==1&&
            Mission.ProgressCounterKey==Delivery.CounterKey&&Mission.ProgressThreshold==Delivery.Required);
    /// <summary>Receivers must be independent, unoccupied passive triggers that the actor can actually enter.</summary>
    internal static ForgeSceneEntity[] AvailableReceivers(ForgeSceneManifest scene,GraphDocument doc)=>
        CollectionObjectiveSettings.AvailableExits(scene,doc).Where(e=>QuestTurnInSettings.CanAttach(scene,e,doc)).ToArray();

    /// <summary>Validate all explicitly selected source identities before any recipe is published.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument doc,IReadOnlySet<Guid> destinations)
    {
        if(!IsValid||!Group.SourcesAvailable(scene,doc)||AvailableReceivers(scene,doc).SingleOrDefault(e=>e.Id==Receiver) is not {} receiver||
            !Delivery.SourcesAvailable(scene,receiver,doc,destinations)||SceneSessionKeyCatalog.WrittenKeys(scene,doc).Contains(Delivery.CompletionKey)||
            (Mission is {} mission&&!mission.TargetAvailable(scene,doc)))return false;
        Guid? actor=ScenePlayer.Read(scene).Id;
        if(scene.Entities.SingleOrDefault(e=>e.Id==actor) is not {} player||SceneBox2D.Read(player) is not {} body)return false;
        return Group.Entities.All(id=>scene.Entities.SingleOrDefault(e=>e.Id==id) is {} item&&SceneBox2D.Read(item) is {} zone&&body.CanCollide(zone));
    }
}
