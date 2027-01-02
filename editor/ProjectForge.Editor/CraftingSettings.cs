using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Repeatable combination of two distinct shared resources into one distinct output, without a quest flag.</summary>
internal sealed record CraftingSettings(string FirstKey,int FirstAmount,string SecondKey,int SecondAmount,string OutputKey,int OutputAmount,
    string SuccessText,string? Key,Guid? Button,int? OutputCapacity=null)
{
    internal static CraftingSettings Default=>new("Craft.Wood",3,"Craft.Fiber",2,"Craft.Kits",1,EditorLocalization.Get("ScriptCraftDefaultSuccess"),"E",null);

    internal int Capacity=>OutputCapacity??int.MaxValue;
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(FirstKey)&&CollectibleScriptSettings.IsCounterKey(SecondKey)&&
        CollectibleScriptSettings.IsCounterKey(OutputKey)&&new[]{FirstKey,SecondKey,OutputKey}.Distinct(StringComparer.Ordinal).Count()==3&&
        FirstAmount is >=1 and <=1_000_000&&SecondAmount is >=1 and <=1_000_000&&OutputAmount is >=1 and <=1_000_000&&OutputAmount<=Capacity&&
        (OutputCapacity is null or >=1 and <=1_000_000||OutputCapacity==int.MaxValue)&&
        SuccessText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(SuccessText)&&(Key is not null||Button.HasValue)&&
        (Key is null||GraphInputKeys.IsSupported(Key))&&(!Button.HasValue||Button.Value!=Guid.Empty);
    internal string NearPrompt=>Key is {} key?EditorLocalization.Format(Button.HasValue?"ScriptCraftNearBoth":"ScriptCraftNearKey",key):
        EditorLocalization.Get("ScriptCraftNearButton");
    internal string Missing(string key,int amount)=>EditorLocalization.Format("ScriptCraftMissing",key,amount);

    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)=>IsValid&&
        QuestTurnInSettings.CanAttach(scene,entity,graph)&&(Key is null||QuestTurnInSettings.AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal))&&
        (Button is null||QuestTurnInSettings.AvailableButtons(scene,graph).Any(button=>button.Id==Button));
}
