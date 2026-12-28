namespace ProjectForge.Editor;

/// <summary>Route only exact persisted branch values 1/2 to two different existing scenes.</summary>
internal sealed record ChoicePortalSettings(string ChoiceKey,Guid FirstScene,Guid SecondScene,string BlockMessage)
{
    internal static ChoicePortalSettings Default=>new("Dialogue.Choice",Guid.Empty,Guid.Empty,EditorLocalization.Get("ScriptChoicePortalBlocked"));
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(ChoiceKey)&&FirstScene!=Guid.Empty&&SecondScene!=Guid.Empty&&FirstScene!=SecondScene&&
        BlockMessage is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(BlockMessage);
    internal bool TargetsValid(IReadOnlySet<Guid> otherScenes)=>IsValid&&otherScenes.Contains(FirstScene)&&otherScenes.Contains(SecondScene);
}
