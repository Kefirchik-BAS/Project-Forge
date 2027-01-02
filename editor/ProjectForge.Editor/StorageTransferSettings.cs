using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Bidirectional full-amount transfers between two shared stocks at one passive station.</summary>
internal sealed record StorageTransferSettings(string CarryKey,string StoredKey,int Amount,int? CarryCapacity,int? StoredCapacity,
    string? DepositKey,Guid? DepositButton,string? WithdrawKey,Guid? WithdrawButton)
{
    internal static StorageTransferSettings Default=>new("Inventory.Parts","Storage.Parts",1,null,null,"E",null,"Q",null);
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(CarryKey)&&CollectibleScriptSettings.IsCounterKey(StoredKey)&&CarryKey!=StoredKey&&
        Amount is >=1 and <=1_000_000&&ValidCapacity(CarryCapacity)&&ValidCapacity(StoredCapacity)&&
        ValidInput(DepositKey,DepositButton)&&ValidInput(WithdrawKey,WithdrawButton)&&
        (DepositKey is null||DepositKey!=WithdrawKey)&&(DepositButton is null||DepositButton!=WithdrawButton);
    private bool ValidCapacity(int? cap)=>cap is null||cap is int value&&value>=Amount&&value<=1_000_000;
    private static bool ValidInput(string? key,Guid? button)=>(key is not null||button.HasValue)&&
        (key is null||GraphInputKeys.IsSupported(key))&&(!button.HasValue||button.Value!=Guid.Empty);
    /// <summary>A catalogue quantity cannot be increased beyond that item's declared capacity.
    /// Existing generic shared stocks remain usable, with no new serialized settings.</summary>
    internal bool CatalogCapacityAllowed(IReadOnlyList<ForgeItemDefinition> items)=>
        items.Where(i=>i.QuantityKey==CarryKey).All(i=>i.Capacity is not int cap||CarryCapacity is int chosen&&chosen<=cap)&&
        items.Where(i=>i.QuantityKey==StoredKey).All(i=>i.Capacity is not int cap||StoredCapacity is int chosen&&chosen<=cap);
    internal int Limit(bool deposit)=>(deposit?StoredCapacity:CarryCapacity)??int.MaxValue;
    internal string Input(bool deposit,bool exact=false)
    {
        string? key=deposit?DepositKey:WithdrawKey;Guid? button=deposit?DepositButton:WithdrawButton;
        return string.Join(" / ",new[]{key,button.HasValue?(exact?button.Value.ToString("D"):EditorLocalization.Get("ScriptStorageHud")):null}.OfType<string>());
    }
    internal string NearPrompt=>EditorLocalization.Format("ScriptStorageNear",Input(true),Input(false));
    internal string Missing(bool deposit)=>EditorLocalization.Format(deposit?"ScriptStorageNoCarry":"ScriptStorageNoStored",Amount);
    internal string Full(bool deposit)=>EditorLocalization.Format(deposit?"ScriptStorageStoredFull":"ScriptStorageCarryFull",Limit(deposit),Amount);
    internal string Success(bool deposit)=>EditorLocalization.Format(deposit?"ScriptStorageDeposited":"ScriptStorageWithdrawn",Amount);

    /// <summary>Both directions must use exact free, mutually distinct inputs on a compatible passive zone.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)=>
        IsValid&&QuestTurnInSettings.CanAttach(scene,entity,graph)&&
        new[]{DepositKey,WithdrawKey}.OfType<string>().All(k=>QuestTurnInSettings.AvailableKeys(scene,graph).Contains(k,StringComparer.Ordinal))&&
        new[]{DepositButton,WithdrawButton}.OfType<Guid>().All(id=>QuestTurnInSettings.AvailableButtons(scene,graph).Any(b=>b.Id==id));
}
