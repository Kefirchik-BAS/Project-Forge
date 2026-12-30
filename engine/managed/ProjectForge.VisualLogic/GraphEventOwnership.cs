using System.Text.Json;

namespace ProjectForge.VisualLogic;

/// <summary>Exact authored event-to-object identities shared by graph compilation and editing.</summary>
public static class GraphEventOwnership
{
    public const string MetadataKey="forge_object_rule_owners_v1";

    /// <summary>Read bounded UUID associations; malformed metadata cannot authorize shared input subscriptions.</summary>
    public static bool TryRead(GraphDocument graph,out Dictionary<Guid,Guid> owners)
    {
        owners=[];
        if(graph.Metadata is not {ValueKind:JsonValueKind.Object} meta||!meta.TryGetProperty(MetadataKey,out var raw))
            return true;
        if(raw.ValueKind!=JsonValueKind.Object)return false;
        foreach(var pair in raw.EnumerateObject())
        {
            if(owners.Count>=64||!Guid.TryParse(pair.Name,out var entry)||entry==Guid.Empty||
                pair.Value.ValueKind!=JsonValueKind.String||!pair.Value.TryGetGuid(out var owner)||owner==Guid.Empty||
                !owners.TryAdd(entry,owner))return false;
        }
        return true;
    }

    /// <summary>One unowned listener reserves the input globally; explicit distinct owners may share it.</summary>
    public static bool Conflicts(IReadOnlyDictionary<Guid,Guid> owners,Guid? owner,Guid existingEntry)=>
        owner is not Guid id||id==Guid.Empty||!owners.TryGetValue(existingEntry,out var existing)||existing==id;
}
