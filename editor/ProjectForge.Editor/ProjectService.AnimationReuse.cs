namespace ProjectForge.Editor;

/// <summary>One saved scene identity and revision; never inferred from its editable name.</summary>
internal sealed record AnimationReuseScene(string File, Guid Id, string Name)
{
    public override string ToString() => $"{Name} ({File}) · {Id:D}";
}
internal sealed record AnimationReuseSource(Guid Id, string Name, int Clips)
{
    public override string ToString() => $"{Name} · {Clips} · {Id:D}";
}
internal sealed record AnimationReuseSources(AnimationReuseScene Scene, string Revision, AnimationReuseSource[] Sources);
internal sealed record AnimationReuseReview(AnimationReuseScene Scene, string Revision, AnimationReuseSource Source,
    SceneAnimationLibrary Library, GroupAnimationCopyFrame[] Assets);

public sealed partial class ProjectService
{
    /// <summary>List other saved scene identities only; invalid or ambiguous UUIDs are never offered.</summary>
    internal async Task<AnimationReuseScene[]> ListAnimationReuseScenesAsync(ForgeProjectManifest project, ForgeSceneManifest target)
    {
        var rows = await ReadSceneRowsAsync(project).ConfigureAwait(false);
        var duplicate = rows.Where(row => row.Id.HasValue).GroupBy(row => row.Id).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet();
        return rows.Where(row => row.Id is Guid id && id != target.SceneId &&
            !string.Equals(row.File, Path.GetFileName(target.SceneFilePath), StringComparison.OrdinalIgnoreCase) &&
            !duplicate.Contains(row.Id) && row.Name is not null).Select(row => new AnimationReuseScene(row.File, row.Id!.Value, row.Name!)).ToArray();
    }

    /// <summary>Read a bounded direct scene and verify the actual UUID/revision, with no writes or graph execution.</summary>
    private async Task<ForgeSceneManifest> ReadAnimationReuseSceneAsync(ForgeProjectManifest project, AnimationReuseScene source)
    {
        var scene = SceneMaterials.Resolve(await ReadSceneManifestFileAsync(ScenePath(project, source.File),
            16L * 1024 * 1024).ConfigureAwait(false), project.Materials);
        if (scene.SceneId != source.Id || scene.SourceRevision is null)
            throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
        return scene;
    }

    /// <summary>Select exact entities with authored animation; bounded scene bytes prevent arbitrary source loading.</summary>
    internal async Task<AnimationReuseSources> ReadAnimationReuseSourcesAsync(ForgeProjectManifest project, AnimationReuseScene source)
    {
        var scene = await ReadAnimationReuseSceneAsync(project, source).ConfigureAwait(false);
        var entities = scene.Entities.Select(e => (Entity: e, Library: SceneAnimationLibrary.Read(e)))
            .Where(item => item.Library is not null).ToArray();
        if (entities.Length > 256)
            throw new InvalidDataException(EditorLocalization.Get("AnimationReuseSourcesLimit"));
        return new(source, scene.SourceRevision!, entities.Select(item =>
            new AnimationReuseSource(item.Entity.Id, item.Entity.Name, item.Library!.Clips.Length)).ToArray());
    }

    /// <summary>Review the complete saved library and every actual frame and atlas rectangle, including the target base image.</summary>
    internal async Task<AnimationReuseReview> InspectAnimationReuseAsync(ForgeProjectManifest project, AnimationReuseSources listed,
        AnimationReuseSource selection, ForgeSceneEntity target, CancellationToken token)
    {
        if (!listed.Sources.Contains(selection) || !AnimationReusePlan.TargetAvailable(target))
            throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
        var scene = await ReadAnimationReuseSceneAsync(project, listed.Scene).ConfigureAwait(false);
        if (scene.SourceRevision != listed.Revision ||
            scene.Entities.SingleOrDefault(e => e.Id == selection.Id) is not { } entity ||
            SceneAnimationLibrary.Read(entity) is not { } library)
            throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        var frames = library.Clips.SelectMany(clip => clip.Clip.VisualFrames).Append(
            new SpriteFrameReference(ForgeSceneSprite2D.ReadAssetPath(target)!, SceneSpriteRegion.Read(target))).ToArray();
        Dictionary<string, GroupAnimationCopyFrame> assets = new(StringComparer.Ordinal);
        long total = 0;
        foreach (var frame in frames)
        {
            token.ThrowIfCancellationRequested();
            if (!assets.TryGetValue(frame.Path, out var image))
            {
                if (assets.Count >= 32) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
                var data = await SceneSpriteSwap.ReadTargetAsync(root, new(ProjectResourceKind.Sprite,
                    Path.GetFileName(frame.Path), frame.Path)).ConfigureAwait(false);
                total += data.Bytes.Length;
                if (total > 64L * 1024 * 1024) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
                assets.Add(frame.Path, image = new(frame.Path, data.Digest, data.Size));
            }
            if (frame.Region is { } crop && !crop.Fits(image.Size))
                throw new InvalidDataException(EditorLocalization.Format("GroupAnimationFrameInvalid", frame.Path));
        }
        token.ThrowIfCancellationRequested();
        // Source must still be identical after reading the dependencies.
        var final = await ReadAnimationReuseSceneAsync(project, listed.Scene).ConfigureAwait(false);
        if (final.SourceRevision != listed.Revision) throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
        return new(listed.Scene, listed.Revision, selection, library, assets.Values.ToArray());
    }
}

/// <summary>Clone only animation data; maintain internal transition topology with independent clip/marker identities.</summary>
internal static class AnimationReusePlan
{
    internal static bool TargetAvailable(ForgeSceneEntity entity) => entity.PrefabInstance is null &&
        SceneAnimationLibrary.Read(entity) is null && ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity));

    /// <summary>Generate fresh identities for all clips and markers; no source entity, graph, C# or other components are copied.</summary>
    internal static SceneAnimationLibrary Clone(SceneAnimationLibrary library)
    {
        library.Validate();
        var used = library.Clips.Select(c => c.Id).Concat(library.Clips.SelectMany(c => c.Clip.Markers ?? [])
            .OfType<AnimationFrameMarker>().Select(m => m.Id)).ToHashSet();
        Guid Fresh()
        {
            Guid id; do { id = Guid.NewGuid(); } while (!used.Add(id));
            return id;
        }
        var ids = library.Clips.ToDictionary(c => c.Id, _ => Fresh());
        AnimationFrameMarker? Marker(AnimationFrameMarker? marker) => marker is null ? null : marker with { Id = Fresh() };
        var clips = library.Clips.Select(clip => new NamedSpriteClip(ids[clip.Id], clip.Name, clip.Clip with
        {
            Frames = clip.Clip.Frames.ToArray(), Regions = clip.Clip.Regions?.ToArray(),
            Holds = clip.Clip.Holds?.ToArray(), Markers = clip.Clip.Markers?.Select(Marker).ToArray()
        }, clip.NextId is Guid next ? ids[next] : null)).ToArray();
        var result = new SceneAnimationLibrary(ids[library.DefaultId], clips, library.MovingId is Guid moving ? ids[moving] : null);
        result.Validate(); return result;
    }
}
