using System.Security.Cryptography;

namespace ProjectForge.Editor;

/// <summary>A read-only source revision and the local groups available in its reset preview.</summary>
internal sealed record PrefabOverrideResetPlan(ForgeSceneEntity Entity, ForgePrefabManifest Source,
    string Revision, PrefabLocalGroup[] Groups);

public sealed partial class ProjectService
{
    /// <summary>Resolve the unique source and show local overrides, without changing either scene or source.</summary>
    internal async Task<PrefabOverrideResetPlan> PreparePrefabOverrideResetAsync(ForgeProjectManifest project, ForgeSceneEntity entity)
    {
        var link = entity.PrefabInstance ?? throw new InvalidDataException("Object has no prefab link.");
        PrefabInstanceRules.Validate(link);
        var source = (await ResolvePrefabSourcesAsync(project, new HashSet<Guid> { link.PrefabId })
            .ConfigureAwait(false))[link.PrefabId];
        return new(entity, source.Manifest, Convert.ToHexStringLower(SHA256.HashData(source.Bytes)),
            PrefabInstanceRules.InspectLocalOverrides(entity, source.Manifest));
    }

    /// <summary>Re-resolve the exact source revision and compute only the requested local-group reset.</summary>
    internal async Task<ForgeSceneEntity> ApplyPrefabOverrideResetAsync(ForgeProjectManifest project,
        PrefabOverrideResetPlan plan, IReadOnlySet<string> selected)
    {
        var current = (await ResolvePrefabSourcesAsync(project, new HashSet<Guid> { plan.Source.PrefabId })
            .ConfigureAwait(false))[plan.Source.PrefabId];
        if (Convert.ToHexStringLower(SHA256.HashData(current.Bytes)) != plan.Revision)
            throw new InvalidDataException("Prefab source changed after preview.");
        var result = PrefabInstanceRules.ResetLocalOverrides(plan.Entity, current.Manifest, selected);
        return selected.Contains("visual") ? SceneMaterials.ResolvePrefabEntity(result, project.Materials) : result;
    }
}
