namespace ProjectForge.Editor;

/// <summary>Terminal event outcome, selected explicitly; a missing destination never becomes a victory.</summary>
internal enum ObjectiveGateAction { Win, ChangeScene }

/// <summary>Bounded authoring choices for a read-only condition on one exact shared Int32.</summary>
internal sealed record ObjectiveGateSettings(string CounterKey, int Threshold, string BlockMessage,
    ObjectiveGateAction Action, Guid? Destination = null)
{
    internal static ObjectiveGateSettings Default => new(CollectibleScriptSettings.Default.CounterKey, 1,
        EditorLocalization.Get("ScriptObjectiveBlocked"), ObjectiveGateAction.Win);
    internal bool IsValid => CollectibleScriptSettings.IsCounterKey(CounterKey) && Threshold is >= 1 and <= 1_000_000 &&
        BlockMessage is not null && BlockMessage.Length <= 160 && !string.IsNullOrWhiteSpace(BlockMessage) &&
        (Action switch
        {
            ObjectiveGateAction.Win => Destination is null,
            ObjectiveGateAction.ChangeScene => Destination is Guid id && id != Guid.Empty,
            _ => false
        });

    /// <summary>Present both required and actual count without calculating a difference that could overflow.</summary>
    internal string FailurePrefix => EditorLocalization.Format("ScriptObjectiveProgress", BlockMessage, Threshold);

    /// <summary>Passive graph-event geometry, independent of any solid body on the same entity.</summary>
    internal static SceneBox2D? PassiveShape(ForgeSceneEntity entity)
    {
        if(!entity.Enabled||SceneDecorBehaviour.Read(entity) is not null)return null;
        if(SceneTriggerZone2D.Read(entity) is {} independent)return independent.SensorShape();
        return SceneBox2D.Read(entity) is {IsTrigger:true,TriggerAction:0,Dynamic:false,Moving:false,OneWay:false,Platformer:false} box?box:null;
    }

    /// <summary>Do not convert a native finish, portal or existing body; a separate zone is already passive.</summary>
    internal static bool SupportsEntity(ForgeSceneEntity entity,bool allowMissingCollider=false)=>
        PassiveShape(entity).HasValue||(allowMissingCollider&&entity.Enabled&&SceneDecorBehaviour.Read(entity) is null&&SceneBox2D.Read(entity) is null);

    /// <summary>Identity validation uses the scene's other valid scene UUIDs, never a display label or selected list index.</summary>
    internal bool TargetsValid(IReadOnlySet<Guid> otherScenes) => IsValid &&
        (Action == ObjectiveGateAction.Win || Destination is Guid id && otherScenes.Contains(id));
}
