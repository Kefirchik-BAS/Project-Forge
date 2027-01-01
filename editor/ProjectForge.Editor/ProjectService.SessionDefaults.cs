using System.Text.Json.Serialization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One authored public Int32 initial value; required fields prevent omitted values from becoming accidental zeroes.</summary>
public sealed record ForgeSessionDefault([property:JsonRequired] string Key,[property:JsonRequired] int Value);

/// <summary>Compatible project manifest defaults; not a checkpoint, graph action or live session.</summary>
internal static class ForgeSessionDefaults
{
    // At most half the serial session's slots are occupied at launch; the other keys can be created by gameplay.
    internal const int MaxEntries=GraphSessionState.MaxKeys/2;

    internal static void Validate(ForgeSessionDefault[]? rows)
    {
        if(rows is null)return;
        if(rows.Length>MaxEntries)throw new InvalidDataException("Too many initial session values.");
        var keys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in rows)
            if(row is null||!CollectibleScriptSettings.IsCounterKey(row.Key)||!keys.Add(row.Key))
                throw new InvalidDataException("Invalid or duplicate initial session key.");
    }

    /// <summary>Only callers explicitly admitting a new run may create a seed. Old projects retain the original empty-session path.</summary>
    internal static GraphSessionState? CreateSession(ForgeProjectManifest project)
    {
        var rows=project.SessionDefaults;
        Validate(rows);
        return rows is {Length:>0}?GraphSessionState.FromValues(rows.Select(r=>new KeyValuePair<string,int>(r.Key,r.Value))):null;
    }
}

public sealed partial class ProjectService
{
    /// <summary>One ordinary revision-checked manifest write; never touch scene files, graph drafts or saved games.</summary>
    internal static async Task<ForgeProjectManifest> UpdateSessionDefaultsAsync(ForgeProjectManifest original,ForgeSessionDefault[] rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var snapshot=rows.ToArray();
        ForgeSessionDefaults.Validate(snapshot);
        if((original.SessionDefaults??[]).SequenceEqual(snapshot))
        {
            await VerifyProjectRevisionAsync(original).ConfigureAwait(false);
            return original;
        }
        return await SaveProjectRevisionAsync(original,original with{SessionDefaults=snapshot.Length==0?null:snapshot}).ConfigureAwait(false);
    }
}
