namespace ProjectForge.Editor;

/// <summary>One reviewed prefab revision and the exact freshly remapped objects it supplies.</summary>
internal sealed record PrefabPlacementPlan(string FileName, Guid PrefabId, bool Linked, byte[] Bytes, ForgeSceneEntity[] Copies);

public sealed partial class ProjectService
{
    /// <summary>Prepare from one exact direct source, requiring unique UUID resolution for linked copies.</summary>
    internal async Task<PrefabPlacementPlan> PreparePrefabPlacementAsync(ForgeProjectManifest project, string file, bool linked)
    {
        var source = await ReadPrefabSourceAsync(project, file).ConfigureAwait(false);
        ForgeSceneEntity[] copies;
        if (linked)
        {
            RequireSinglePrefab(source.Manifest);
            var resolved = (await ResolvePrefabSourcesAsync(project, new HashSet<Guid> { source.Manifest.PrefabId }).ConfigureAwait(false))[source.Manifest.PrefabId];
            if (!resolved.Bytes.AsSpan().SequenceEqual(source.Bytes)) throw new InvalidDataException(EditorLocalization.Get("PrefabPlacementStale"));
            copies = [SceneMaterials.ResolvePrefabEntity(PrefabInstanceRules.Instantiate(source.Manifest), project.Materials)];
        }
        else copies = SceneMaterials.ResolvePrefabEntities(RemapPrefabEntities(source.Manifest.OrderedEntities()).Select(EncounterCopyPolicy.IndependentCopy).ToArray(), project.Materials);
        ValidateSceneEntities(copies);
        return new(file, source.Manifest.PrefabId, linked, source.Bytes, copies);
    }

    /// <summary>Recheck reviewed bytes and linked UUID uniqueness before publishing to the scene.</summary>
    internal async Task ConfirmPrefabPlacementAsync(ForgeProjectManifest project, PrefabPlacementPlan plan)
    {
        var source = await ReadPrefabSourceAsync(project, plan.FileName).ConfigureAwait(false);
        if (source.Manifest.PrefabId != plan.PrefabId || !source.Bytes.AsSpan().SequenceEqual(plan.Bytes))
            throw new InvalidDataException(EditorLocalization.Get("PrefabPlacementStale"));
        if (plan.Linked)
        {
            var resolved = (await ResolvePrefabSourcesAsync(project, new HashSet<Guid> { plan.PrefabId }).ConfigureAwait(false))[plan.PrefabId];
            if (!resolved.Bytes.AsSpan().SequenceEqual(plan.Bytes)) throw new InvalidDataException(EditorLocalization.Get("PrefabPlacementStale"));
        }
    }
}
