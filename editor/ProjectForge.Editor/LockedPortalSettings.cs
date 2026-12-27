using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Explicit reusable access check. Keys are not spent because destination startup is outside a graph transaction.</summary>
internal sealed record LockedPortalSettings(string CounterKey,int Required,string BlockMessage,string? Key,Guid? Button,Guid Destination)
{
    internal ObjectiveGateSettings Gate => new(CounterKey,Required,BlockMessage,ObjectiveGateAction.ChangeScene,Destination);
    internal bool IsValid => Gate.IsValid && (Key is not null||Button.HasValue) &&
        (Key is null||GraphInputKeys.IsSupported(Key)) && (!Button.HasValue||Button.Value!=Guid.Empty);
    internal string NearPrompt => Key is { } key
        ? EditorLocalization.Format(Button.HasValue?"ScriptLockedPortalNearBoth":"ScriptLockedPortalNearKey",key)
        : EditorLocalization.Get("ScriptLockedPortalNearButton");
    /// <summary>Share quest proximity and free-input guards; no graph event or native portal is overwritten.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph,IReadOnlySet<Guid> destinations) =>
        IsValid && Destination!=scene.SceneId && Gate.TargetsValid(destinations) && QuestTurnInSettings.CanAttach(scene,entity,graph) &&
        (Key is null||QuestTurnInSettings.AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal)) &&
        (Button is null||QuestTurnInSettings.AvailableButtons(scene,graph).Any(button=>button.Id==Button));
}
