namespace ProjectForge.Editor;

/// <summary>Supported 2D resource dependency families and exact, existing audit entries.</summary>
internal enum DependencyResourceKind { Sprite, Audio, Material, Scene, Graph }
internal sealed record DependencyResourceRow(DependencyResourceKind Kind, AssetAuditEntry Entry);
internal sealed record DependencyScanIssue(DependencyResourceKind Kind, string Reason);
internal sealed record DependencySearchSnapshot(DependencyResourceRow[] Rows, DependencyScanIssue[] Issues);

/// <summary>Read-only cross-family search; file contents are only examined by the existing bounded audits.</summary>
internal static class ProjectDependencySearch
{
    internal const int MaxRowsPerFamily = 8192;
    internal const int MaxDisplayedRows = 2048;
    internal const int MaxDisplayedReferences = 256;

    /// <summary>Search all terms across resource names, known references, and diagnostics, without filesystem reads.</summary>
    internal static DependencyResourceRow[] Filter(IEnumerable<DependencyResourceRow> rows, DependencyResourceKind? kind,
        AssetAuditStatus? status, string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return rows.Where(row => (!kind.HasValue || row.Kind == kind) && (!status.HasValue || row.Entry.Status == status) &&
            words.All(word => row.Entry.AssetPath.Contains(word, StringComparison.OrdinalIgnoreCase) ||
                row.Entry.Diagnostic?.Contains(word, StringComparison.OrdinalIgnoreCase) == true ||
                row.Entry.References.Any(reference => reference.Contains(word, StringComparison.OrdinalIgnoreCase)))).ToArray();
    }
}

public sealed partial class ProjectService
{
    /// <summary>Run each existing resource audit independently, preserving successful families and explicitly exposing incomplete ones.</summary>
    internal async Task<DependencySearchSnapshot> InspectDependenciesAsync(ForgeProjectManifest project, ForgeSceneManifest? active)
    {
        var rows = new List<DependencyResourceRow>();
        var issues = new List<DependencyScanIssue>();
        async Task Scan(DependencyResourceKind kind, Func<Task<AssetAuditEntry[]>> load)
        {
            try
            {
                var entries = await load().ConfigureAwait(false);
                // Keep the underlying audit's severity ordering; never imply that omitted rows were checked by this report.
                if (entries.Length > ProjectDependencySearch.MaxRowsPerFamily)
                    issues.Add(new(kind, EditorLocalization.Format("DependencyLimit", ProjectDependencySearch.MaxRowsPerFamily)));
                rows.AddRange(entries.Take(ProjectDependencySearch.MaxRowsPerFamily).Select(entry => new DependencyResourceRow(kind, entry)));
            }
            catch (Exception error) when (IsInspectionInputError(error))
            {
                issues.Add(new(kind, error.Message));
            }
        }

        // Sequential scanning deliberately avoids overlapping expensive catalog reads.
        await Scan(DependencyResourceKind.Sprite, () => InspectSpriteAssetsAsync(project, active)).ConfigureAwait(false);
        await Scan(DependencyResourceKind.Audio, () => InspectAudioAssetsAsync(project)).ConfigureAwait(false);
        await Scan(DependencyResourceKind.Material, () => InspectMaterialsAsync(project, active)).ConfigureAwait(false);
        await Scan(DependencyResourceKind.Scene, async () =>
        {
            var (entries, report) = await InspectSceneDependenciesAsync(project, active).ConfigureAwait(false);
            if (report.Truncated || report.UnreadableGraphs.Length > 0)
                issues.Add(new(DependencyResourceKind.Scene, EditorLocalization.Format("SceneConnectionsPartial", report.UnreadableGraphs.Length)));
            return entries;
        }).ConfigureAwait(false);
        await Scan(DependencyResourceKind.Graph, async () =>
        {
            var (entries, incomplete) = await InspectGraphDependenciesAsync(project, active).ConfigureAwait(false);
            if (incomplete) issues.Add(new(DependencyResourceKind.Graph, EditorLocalization.Get("DependencyGraphPartial")));
            return entries;
        }).ConfigureAwait(false);
        return new(rows.OrderBy(row => row.Entry.Status == AssetAuditStatus.MissingOrUnsafe ? 0 :
                row.Entry.Status == AssetAuditStatus.NoKnownReferences ? 1 : 2)
            .ThenBy(row => row.Kind).ThenBy(row => row.Entry.AssetPath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.Entry.AssetPath, StringComparer.Ordinal).ToArray(), issues.ToArray());
    }
}
