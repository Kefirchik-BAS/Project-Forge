using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Exact saved scene identities and immutable HUD snapshots, never inferred from display names.</summary>
internal sealed record HudReuseScene(string File, Guid Id, string Name)
{
    public override string ToString() => $"{Name} ({File}) · {Id:D}";
}
internal sealed record HudReuseSource(HudReuseScene Scene, string Revision, HudDocument Document);
internal sealed record HudReuseContext(ProjectService Service, ForgeProjectManifest Project,
    ForgeSceneManifest Target, Func<bool> Current);

/// <summary>Copy only self-contained read-only presentation; scene-local graph identities are not transferable.</summary>
internal static class HudReusePlan
{
    internal static HudText[] Elements(HudDocument document) =>
        document.Texts.Concat(document.Images).Concat(document.Meters).Concat(document.Buttons).ToArray();

    internal static string? Exclusion(HudText item) => item is HudButton ? "HudReuseButtonExcluded" :
        item.Binding?.Source == HudValueSource.GraphInt ? "HudReuseGraphExcluded" : null;

    /// <summary>Append in existing per-type draw order, retaining every current element and giving imported elements fresh UUIDs.</summary>
    internal static HudDocument Append(HudDocument draft, HudDocument source, IReadOnlySet<Guid> selected)
    {
        HudLayout.Validate(draft); HudLayout.Validate(source);
        var rows = Elements(source).Where(item => selected.Contains(item.Id)).ToArray();
        if (selected.Count == 0 || rows.Length != selected.Count || rows.Any(item => Exclusion(item) is not null))
            throw new InvalidDataException(EditorLocalization.Get("HudReuseChoose"));
        if (draft.Texts.Length + rows.Count(item => item is not (HudImage or HudMeter)) > HudLayout.MaxTexts ||
            draft.Images.Length + rows.OfType<HudImage>().Count() > HudLayout.MaxImages ||
            draft.Meters.Length + rows.OfType<HudMeter>().Count() > HudLayout.MaxMeters)
            throw new InvalidDataException(EditorLocalization.Get("GenreLimit"));
        var used = Elements(draft).Concat(Elements(source)).Select(item => item.Id).ToHashSet();
        Guid Fresh()
        {
            Guid id; do { id = Guid.NewGuid(); } while (!used.Add(id));
            return id;
        }
        var result = draft with
        {
            Texts = draft.Texts.Concat(source.Texts.Where(item => selected.Contains(item.Id)).Select(item => item with { Id = Fresh() })).ToArray(),
            Images = draft.Images.Concat(source.Images.Where(item => selected.Contains(item.Id)).Select(item => item with { Id = Fresh() })).ToArray(),
            Meters = draft.Meters.Concat(source.Meters.Where(item => selected.Contains(item.Id)).Select(item => item with { Id = Fresh() })).ToArray()
        };
        HudLayout.Validate(result);
        return result;
    }
}

public sealed partial class ProjectService
{
    /// <summary>Read bounded scene catalog identities, refusing duplicate IDs and the active target scene.</summary>
    internal async Task<HudReuseScene[]> ListHudReuseScenesAsync(ForgeProjectManifest project, ForgeSceneManifest target)
    {
        var rows = await ReadSceneRowsAsync(project).ConfigureAwait(false);
        var duplicates = rows.Where(row => row.Id.HasValue).GroupBy(row => row.Id).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();
        return rows.Where(row => row.Id is Guid id && id != target.SceneId &&
            !string.Equals(row.File, Path.GetFileName(target.SceneFilePath), StringComparison.OrdinalIgnoreCase) &&
            !duplicates.Contains(row.Id) && row.Name is not null)
            .Select(row => new HudReuseScene(row.File, row.Id!.Value, row.Name!)).ToArray();
    }

    /// <summary>Load the exact saved scene revision without accessing a graph or executing any game code.</summary>
    internal async Task<HudReuseSource> ReadHudReuseSourceAsync(ForgeProjectManifest project, HudReuseScene source)
    {
        var scene = await ReadSceneManifestFileAsync(ScenePath(project, source.File), 16L * 1024 * 1024).ConfigureAwait(false);
        if (scene.SceneId != source.Id || scene.SourceRevision is null)
            throw new InvalidDataException(EditorLocalization.Get("HudReuseChanged"));
        return new(source, scene.SourceRevision, SceneHud.Read(scene));
    }

    /// <summary>All selected images must exist, decode within the existing runtime pixel bounds, and remain project-local.
    /// No source is written or replaced; a failed check rejects the full selection.</summary>
    internal static void ValidateHudReuseImages(HudReuseContext context, HudDocument document, HudText[] chosen)
    {
        string directory = Path.GetDirectoryName(context.Project.ProjectFilePath)!;
        long remaining = 64L * 1024 * 1024;
        foreach (var asset in chosen.OfType<HudImage>().Select(image => image.AssetPath).Distinct(StringComparer.Ordinal))
        {
            var path = ProjectSpritePath.Resolve(directory, asset) ?? throw new InvalidDataException(EditorLocalization.Get("HudImageMissing") + ": " + asset);
            long size = new FileInfo(path).Length;
            if (size <= 0 || size > remaining) throw new InvalidDataException(EditorLocalization.Get("HudReuseImageLimit"));
            remaining -= size;
            try { SpriteImageValidation.Validate(path, size); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
            { throw new InvalidDataException(EditorLocalization.Get("HudReuseImageInvalid") + ": " + asset, error); }
            if (ProjectSpritePath.Resolve(directory, asset) != path || new FileInfo(path).Length != size)
                throw new InvalidDataException(EditorLocalization.Get("HudReuseChanged"));
        }
        // Also checks existing draft references and selected nine-slice geometry, just as ordinary HUD Save does.
        SceneHud.ValidateImageReferences(directory, SceneHud.Write(context.Target, document));
    }
}
