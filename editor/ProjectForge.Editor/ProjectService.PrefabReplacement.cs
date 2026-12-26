using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>A bounded, exact-source replacement plan. It is created before the explicit confirmation dialog.</summary>
internal sealed record PrefabReplacementPlan(Guid ProjectId, string ProjectPath, string FileName,
    ForgePrefabManifest Before, ForgePrefabManifest After, byte[] ExpectedBytes, byte[] ReplacementBytes, bool Changed);

public sealed partial class ProjectService
{
    /// <summary>Prepare a source replacement from an independent standalone object while retaining both source identities.</summary>
    internal async Task<PrefabReplacementPlan> PreparePrefabReplacementAsync(ForgeProjectManifest project,
        string file, ForgeSceneEntity entity)
    {
        if (entity.ParentId.HasValue || entity.PrefabInstance is not null)
            throw new InvalidDataException("Choose an independent standalone object for source replacement.");
        var source = await ReadPrefabSourceAsync(project, file).ConfigureAwait(false);
        RequireSinglePrefab(source.Manifest);
        _ = await ResolvePrefabAsync(project, source.Manifest.PrefabId).ConfigureAwait(false);
        var replacement = source.Manifest with { Root = entity with
            { Id = source.Manifest.Root.Id, ParentId = null, PrefabInstance = null } };
        ValidatePrefab(replacement);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(replacement, PrefabJsonOptions);
        if (bytes.Length > MaxPrefabBytes) throw new InvalidDataException("Prefab is too large.");
        bool changed = !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(source.Manifest, PrefabJsonOptions),
            JsonSerializer.SerializeToElement(replacement, PrefabJsonOptions));
        return new(project.ProjectId, project.ProjectFilePath, file, source.Manifest, replacement, source.Bytes, bytes, changed);
    }

    /// <summary>Prepare an independent branch replacement; unchanged content retains every original byte and UUID.</summary>
    internal async Task<PrefabReplacementPlan> PrepareBranchPrefabReplacementAsync(ForgeProjectManifest project,
        string file, ForgeSceneEntity[] scene, Guid rootId)
    {
        var source = await ReadPrefabSourceAsync(project, file).ConfigureAwait(false);
        if (source.Manifest.SchemaVersion != 2) throw new InvalidDataException(EditorLocalization.Get("PrefabBranchSourceRequired"));
        _ = await ResolvePrefabAsync(project, source.Manifest.PrefabId).ConfigureAwait(false);
        var captured = CaptureBranchPrefab(source.Manifest.Name, scene, rootId) with { PrefabId = source.Manifest.PrefabId };
        if (SameBranchContent(source.Manifest, captured))
            return new(project.ProjectId, project.ProjectFilePath, file, source.Manifest, source.Manifest, source.Bytes, source.Bytes, false);
        var replacement = RemapBranchPrefab(captured, source.Manifest.Root.Id);
        ValidatePrefab(replacement);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(replacement, PrefabJsonOptions);
        if (bytes.Length > MaxPrefabBytes) throw new InvalidDataException("Prefab is too large.");
        return new(project.ProjectId, project.ProjectFilePath, file, source.Manifest, replacement, source.Bytes, bytes, true);
    }

    /// <summary>Replace only the confirmed source revision, preserving previous bytes in a unique project-local backup.</summary>
    internal async Task<string?> ApplyPrefabReplacementAsync(ForgeProjectManifest project, PrefabReplacementPlan plan)
    {
        if (project.ProjectId != plan.ProjectId || !string.Equals(project.ProjectFilePath, plan.ProjectPath, StringComparison.Ordinal))
            throw new InvalidDataException("Prefab replacement belongs to another project.");
        if (!plan.Changed) return null;
        ValidatePrefab(plan.Before); ValidatePrefab(plan.After);
        if (plan.Before.SchemaVersion != plan.After.SchemaVersion || plan.Before.PrefabId != plan.After.PrefabId || plan.Before.Root.Id != plan.After.Root.Id ||
            plan.Before.Name != plan.After.Name || plan.ReplacementBytes.Length > MaxPrefabBytes ||
            !JsonSerializer.SerializeToUtf8Bytes(plan.After, PrefabJsonOptions).AsSpan().SequenceEqual(plan.ReplacementBytes))
            throw new InvalidDataException("Prefab replacement changed source identity.");
        return await WritePrefabRevisionAsync(project, plan.FileName, plan.Before.PrefabId,
            plan.ExpectedBytes, plan.ReplacementBytes).ConfigureAwait(false);
    }

    /// <summary>Stage authorized revision bytes beside the source, revalidate, then replace atomically with a fresh backup.</summary>
    private async Task<string> WritePrefabRevisionAsync(ForgeProjectManifest project, string fileName, Guid prefabId,
        byte[] expected, byte[] replacement, Func<Task>? revalidateCandidate = null)
    {
        _ = await ResolvePrefabAsync(project, prefabId).ConfigureAwait(false);
        var source = await ReadPrefabSourceAsync(project, fileName).ConfigureAwait(false);
        if (source.Manifest.PrefabId != prefabId || !source.Bytes.AsSpan().SequenceEqual(expected))
            throw new InvalidDataException("Prefab changed after confirmation was prepared.");
        // Stage in the same folder, then recheck the complete old revision before the atomic replacement.
        string suffix = Guid.NewGuid().ToString("N");
        string temporary = source.Path + "." + suffix + ".tmp";
        string backup = source.Path + "." + suffix + ".bak";
        bool ownsTemporary = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemporary = true;
                await stream.WriteAsync(replacement).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            if (revalidateCandidate is not null) await revalidateCandidate().ConfigureAwait(false);
            var latest = await ReadPrefabSourceAsync(project, fileName).ConfigureAwait(false);
            if (!string.Equals(source.Path, latest.Path, StringComparison.Ordinal) ||
                !latest.Bytes.AsSpan().SequenceEqual(expected))
                throw new InvalidDataException("Prefab changed while preparing replacement.");
            if (File.Exists(backup) || Directory.Exists(backup)) throw new IOException("Prefab backup path already exists.");
            File.Replace(temporary, latest.Path, backup);
            return Path.GetFileName(backup);
        }
        finally
        {
            if (ownsTemporary && File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
