using System.Text.Json.Serialization;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>A project-wide named item; its immutable public quantity key is the link used by existing graphs, HUD and saves.</summary>
public sealed record ForgeItemDefinition(
    [property:JsonRequired] Guid Id,
    [property:JsonRequired] string Name,
    [property:JsonRequired] string QuantityKey,
    [property:JsonRequired] string Icon,
    [property:JsonRequired] int PickupAmount,
    [property:JsonRequired] int? Capacity,
    [property:JsonRequired] string UseMode,
    [property:JsonRequired] int Cost,
    [property:JsonRequired] int Healing,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] string? EffectKey=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] int EffectAmount=0)
{
    internal InventorySlotSpec Slot()=>new(Name,QuantityKey,Icon,UseMode switch
    { "consume"=>InventorySlotAction.Consume,"heal"=>InventorySlotAction.Heal,"grant_shared"=>InventorySlotAction.GrantShared,_=>InventorySlotAction.None },Cost,Healing,EffectKey,EffectAmount);
    internal CollectibleScriptSettings Pickup()=>new(QuantityKey,PickupAmount,Name+" × ",Capacity);
    internal bool Valid=>Id!=Guid.Empty&&Name is {Length:>0 and <=40}&&Name==Name.Trim()&&
        !Name.Any(char.IsControl)&&CollectibleScriptSettings.IsCounterKey(QuantityKey)&&HudLayout.IsAssetPath(Icon)&&
        !string.IsNullOrWhiteSpace(Icon)&&UseMode is "none" or "consume" or "heal" or "grant_shared"&&Slot().IsValid&&Pickup().IsValid;
    public override string ToString()=>Name+" · "+QuantityKey;
}

internal static class ProjectItems
{
    internal const int Maximum=64;
    internal static string NewKey(Guid id)=>"Item."+id.ToString("N");
    /// <summary>A detached definition copy, never a copy of the player's saved quantity or graph writers.</summary>
    internal static ForgeItemDefinition CopyDefinition(ForgeItemDefinition source,IReadOnlyCollection<ForgeItemDefinition> draft,
        IEnumerable<string> reservedKeys)
    {
        if(!source.Valid||draft.Count>=Maximum||!draft.Contains(source))
            throw new InvalidOperationException(EditorLocalization.Get("ProjectItemsInvalid"));
        var reserved=reservedKeys.Concat(draft.Select(i=>i.QuantityKey)).Concat(draft.Select(i=>i.EffectKey).OfType<string>()).ToHashSet(StringComparer.Ordinal);
        Guid id;string key;
        do{id=Guid.NewGuid();key=NewKey(id);}while(draft.Any(i=>i.Id==id)||reserved.Contains(key));
        string suffix=L(" (копия)"," (copy)"),label="";
        for(int i=1;i<=Maximum+1;i++)
        {
            string ending=i==1?suffix:suffix+" "+i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string stem=source.Name[..Math.Min(source.Name.Length,40-ending.Length)].TrimEnd();
            // The input limit is UTF-16; never split a surrogate pair at the copied name boundary.
            if(stem.Length>0&&char.IsHighSurrogate(stem[^1]))stem=stem[..^1].TrimEnd();
            label=stem+ending;
            if(!draft.Any(d=>string.Equals(d.Name,label,StringComparison.OrdinalIgnoreCase)))break;
        }
        var copy=source with{Id=id,QuantityKey=key,Name=label};
        if(!copy.Valid)throw new InvalidOperationException(EditorLocalization.Get("ProjectItemsInvalid"));
        return copy;
    }
    internal static void Validate(ForgeItemDefinition[]? rows)
    {
        if(rows is null)return;
        if(rows.Length>Maximum||rows.Any(r=>r is null||!r.Valid)||
            rows.Select(r=>r.Id).Distinct().Count()!=rows.Length||
            rows.Select(r=>r.QuantityKey).Distinct(StringComparer.Ordinal).Count()!=rows.Length||
            rows.Any(row=>row.EffectKey is string target&&rows.Any(other=>other.QuantityKey==target)))
            throw new InvalidDataException(EditorLocalization.Get("ProjectItemsInvalid"));
    }
    internal static ForgeItemDefinition[] List(ForgeProjectManifest project)
    {
        Validate(project.Items);return project.Items??[];
    }
    internal static string L(string ru,string en)=>EditorLocalization.Get("ProjectItemsTitle")=="Item library"?en:ru;
    internal sealed record Choice(ForgeItemDefinition? Item)
    {
        public override string ToString()=>Item is {} item?item.Name+" · "+Path.GetFileName(item.Icon)+" · "+item.Id.ToString("N")[..6]:L("Вручную / прежний ключ","Manual / legacy key");
    }
    internal static Choice[] Choices(IEnumerable<ForgeItemDefinition> items)=>new[]{new Choice(null)}
        .Concat(items.OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id).Select(i=>new Choice(i))).ToArray();
}

public sealed partial class ProjectService
{
    /// <summary>Revision-checked catalogue save. Old graph keys, session defaults and checkpoint data are never renamed or deleted.</summary>
    internal static async Task<ForgeProjectManifest> UpdateItemsAsync(ForgeProjectManifest project,ForgeItemDefinition[] rows)
    {
        var snapshot=rows.ToArray();ProjectItems.Validate(snapshot);
        var original=ProjectItems.List(project);
        if(snapshot.Any(row=>original.Any(old=>old.Id==row.Id&&old.QuantityKey!=row.QuantityKey)))
            throw new InvalidDataException(EditorLocalization.Get("ProjectItemsInvalid"));
        await VerifyProjectRevisionAsync(project).ConfigureAwait(false);
        if(original.SequenceEqual(snapshot))return project;
        string root=Path.GetDirectoryName(project.ProjectFilePath)!;
        // Check the actual changed icon bytes, not just a filename from the asset browser.
        foreach(var item in snapshot.Where(row=>!original.Contains(row)))
            _=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(item.Icon),item.Icon)).ConfigureAwait(false);
        return await SaveProjectRevisionAsync(project,project with{Items=snapshot.Length==0?null:snapshot}).ConfigureAwait(false);
    }
}
