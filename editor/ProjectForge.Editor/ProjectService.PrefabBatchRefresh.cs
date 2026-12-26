using System.Security.Cryptography;

namespace ProjectForge.Editor;

/// <summary>One preview row records original identity, source and the actual proposed materialized changes.</summary>
internal sealed record PrefabBatchRefreshRow(ForgeSceneEntity Before, PrefabRefreshResult Result)
{
    internal bool Changed => !ReferenceEquals(Before, Result.Entity);
}

/// <summary>Complete immutable-by-convention scene proposal and exact source revision signatures.</summary>
internal sealed record PrefabBatchRefreshPlan(ForgeSceneManifest Scene, ForgeSceneEntity[] Entities,
    PrefabBatchRefreshRow[] Rows, Dictionary<Guid, string> Revisions)
{
    internal int Changed => Rows.Count(row => row.Changed);
}

public sealed partial class ProjectService
{
    /// <summary>Resolve each source once, apply the same three-way rule to every target, and validate the entire result.</summary>
    internal async Task<PrefabBatchRefreshPlan> PreparePrefabBatchRefreshAsync(ForgeProjectManifest project,
        ForgeSceneManifest scene, IReadOnlySet<Guid> targetIds)
    {
        if (targetIds.Count == 0) throw new InvalidDataException("Choose linked prefab instances.");
        var targets = scene.Entities.Where(entity => targetIds.Contains(entity.Id)).ToArray();
        if (targets.Length != targetIds.Count || targets.Any(entity => entity.PrefabInstance is null))
            throw new InvalidDataException("Prefab batch contains an invalid target.");
        foreach (var target in targets) PrefabInstanceRules.Validate(target.PrefabInstance);
        var sources = await ResolvePrefabSourcesAsync(project,
            targets.Select(entity => entity.PrefabInstance!.PrefabId).ToHashSet()).ConfigureAwait(false);
        var rows = targets.Select(entity => new PrefabBatchRefreshRow(entity,
            ResolvePrefabRefresh(project, PrefabInstanceRules.Refresh(entity, sources[entity.PrefabInstance!.PrefabId].Manifest)))).ToArray();
        var changed = rows.Where(row => row.Changed).ToDictionary(row => row.Before.Id, row => row.Result.Entity);
        var entities = scene.Entities.Select(entity => changed.GetValueOrDefault(entity.Id, entity)).ToArray();
        ValidateLinkedPrefabScene(entities);
        var revisions = sources.ToDictionary(pair => pair.Key,
            pair => Convert.ToHexStringLower(SHA256.HashData(pair.Value.Bytes)));
        return new(scene, entities, rows, revisions);
    }

    /// <summary>Re-resolve the exact confirmed source contents; fail before any scene mutation if a source changed.</summary>
    internal async Task ConfirmPrefabBatchRevisionsAsync(ForgeProjectManifest project, PrefabBatchRefreshPlan plan)
    {
        var sources = await ResolvePrefabSourcesAsync(project, plan.Revisions.Keys.ToHashSet()).ConfigureAwait(false);
        foreach (var pair in sources)
            if (Convert.ToHexStringLower(SHA256.HashData(pair.Value.Bytes)) != plan.Revisions[pair.Key])
                throw new InvalidDataException("Prefab source changed after preview: " + pair.Key);
    }
}
