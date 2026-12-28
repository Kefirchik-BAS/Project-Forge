using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Two explicit, exclusive dialogue options with a persistent shared decision.</summary>
internal sealed record BranchConversationSettings(string StateKey,string Prompt,string FirstText,string SecondText,
    string? FirstKey,Guid? FirstButton,string? SecondKey,Guid? SecondButton)
{
    internal static BranchConversationSettings Default=>new("Dialogue.Choice",EditorLocalization.Get("ScriptBranchPrompt"),
        EditorLocalization.Get("ScriptBranchFirstDefault"),EditorLocalization.Get("ScriptBranchSecondDefault"),"1",null,"2",null);

    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(StateKey)&&ValidText(Prompt)&&ValidText(FirstText)&&ValidText(SecondText)&&
        ValidInput(FirstKey,FirstButton)&&ValidInput(SecondKey,SecondButton)&&
        (FirstKey is null||FirstKey!=SecondKey)&&(FirstButton is null||FirstButton!=SecondButton);
    private static bool ValidText(string? value)=>value is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(value);
    private static bool ValidInput(string? key,Guid? button)=>(key is not null||button.HasValue)&&
        (key is null||GraphInputKeys.IsSupported(key))&&(!button.HasValue||button.Value!=Guid.Empty);

    /// <summary>Use only unused inputs and a decision key without existing known writers in this scene.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)=>
        IsValid&&QuestTurnInSettings.CanAttach(scene,entity,graph)&&!SceneSessionKeyCatalog.WrittenKeys(scene,graph).Contains(StateKey)&&
        new[]{FirstKey,SecondKey}.OfType<string>().All(k=>QuestTurnInSettings.AvailableKeys(scene,graph).Contains(k,StringComparer.Ordinal))&&
        new[]{FirstButton,SecondButton}.OfType<Guid>().All(id=>QuestTurnInSettings.AvailableButtons(scene,graph).Any(b=>b.Id==id));
}
