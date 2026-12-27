namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Derive incoming scene dependencies from exactly the catalog used by the direct scene connection map.</summary>
    private async Task<(AssetAuditEntry[] Entries, SceneConnectionsReport Report)> InspectSceneDependenciesAsync(
        ForgeProjectManifest project, ForgeSceneManifest? active)
    {
        var catalog = await LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
        var report = await ReadSceneConnectionsFromCatalogAsync(project, catalog).ConfigureAwait(false);
        bool incomplete = report.Truncated || report.UnreadableGraphs.Length > 0;
        var names = catalog.ToDictionary(scene => scene.SceneId, scene => scene.Name);
        var used = new Dictionary<Guid, List<string>>();
        var entries = new List<AssetAuditEntry>();
        void Reference(Guid id, string source)
        {
            if (!used.TryGetValue(id, out var references)) used[id] = references = [];
            references.Add(source);
        }
        string Description(SceneConnection link) => "Scenes/" + link.SourceFile + " · " + names[link.SourceId] + " · " +
            link.SourceId.ToString("D") + " · " + EditorLocalization.Get(link.Graph ? "GraphEditor" : "ZonePortal") +
            " · " + (link.Graph ? "" : link.ReferenceName + " · ") + link.ReferenceId.ToString("D") +
            (link.Disabled ? " · " + EditorLocalization.Get("SceneEventsDisabled") : "");

        // Startup is a known project-level use even if there are no portals into that scene.
        string startup = Path.GetFileName(project.ProjectFilePath) + " · " + EditorLocalization.Get("DependencySceneStartup");
        if (project.DefaultScene is Guid start && catalog.Any(scene => scene.SceneId == start)) Reference(start, startup);
        else entries.Add(new((project.DefaultScene?.ToString("D") ?? "—") + " · " + startup,
            AssetAuditStatus.MissingOrUnsafe, [startup], EditorLocalization.Get("DependencySceneStartupMissing")));

        foreach (var link in report.Links)
        {
            string source = Description(link);
            if (!link.Invalid && link.TargetId is Guid target) Reference(target, source);
            else entries.Add(new(link.SourceName + " → " + link.TargetName + " · " + link.ReferenceId.ToString("D"),
                AssetAuditStatus.MissingOrUnsafe, [source], EditorLocalization.Get("DependencySceneInvalid")));
        }
        foreach (var scene in catalog)
        {
            var references = used.GetValueOrDefault(scene.SceneId);
            // An unreadable graph or bounded scan can hide incoming references. Do not claim an unknown absence.
            if (references is null && incomplete) continue;
            entries.Add(new("Scenes/" + Path.GetFileName(scene.SceneFilePath) + " · " + scene.Name + " · " + scene.SceneId.ToString("D"),
                references is null ? AssetAuditStatus.NoKnownReferences : AssetAuditStatus.Used,
                references?.Order(StringComparer.Ordinal).ToArray() ?? []));
        }
        return (entries.ToArray(), report);
    }
}
