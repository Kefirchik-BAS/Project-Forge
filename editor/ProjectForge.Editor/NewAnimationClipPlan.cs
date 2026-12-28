using Avalonia;

namespace ProjectForge.Editor;

internal sealed record NewAnimationClipRequest(string Name, int Fps, bool Loop, bool Atlas, int Columns, int Rows, ProjectResourceEntry[] Entries)
{
    internal bool Same(NewAnimationClipRequest other) => Name == other.Name && Fps == other.Fps && Loop == other.Loop &&
        Atlas == other.Atlas && Columns == other.Columns && Rows == other.Rows && Entries.SequenceEqual(other.Entries);
}
internal sealed record NewAnimationClipAsset(ProjectResourceEntry Entry, string Digest, PixelSize Size);
internal sealed record NewAnimationClipReview(NewAnimationClipRequest Request, NewAnimationClipAsset[] Assets, SpriteFrameReference[] Frames);

/// <summary>Build a named clip without replacing another clip or extracting new image files.</summary>
internal static class NewAnimationClipPlan
{
    internal const int ImageLimit = 32;
    private const long ByteLimit = 64L * 1024 * 1024;

    internal static int Capacity(SceneAnimationLibrary? library) => library?.Clips.Length >= SceneAnimationLibrary.MaxClips
        ? 0 : Math.Min(SceneSpriteAnimation.MaxFrames, SceneAnimationLibrary.MaxTotalFrames - (library?.Clips.Sum(c => c.Clip.Frames.Length) ?? 0));

    /// <summary>Check current name, ordered exact paths and requested frame budget before reading images.</summary>
    internal static bool Valid(NewAnimationClipRequest request, int capacity, IReadOnlySet<string> existing) =>
        SceneAnimationLibrary.ValidName(request.Name) && !existing.Contains(request.Name) && request.Fps is >= 1 and <= 60 &&
        request.Entries.Length is >= 1 and <= ImageLimit &&
        request.Entries.All(e => e.Kind == ProjectResourceKind.Sprite && SceneSpriteAnimation.IsFramePath(e.RelativePath)) &&
        request.Entries.Select(e => e.RelativePath).Distinct(StringComparer.Ordinal).Count() == request.Entries.Length &&
        (request.Atlas ? request.Entries.Length == 1 && request.Columns > 0 && request.Rows > 0 &&
            (long)request.Columns * request.Rows is >= 2 && (long)request.Columns * request.Rows <= capacity :
            request.Entries.Length <= capacity && request.Columns == 0 && request.Rows == 0);

    /// <summary>Read bounded, strictly decoded project images and calculate exact row-major atlas rectangles.</summary>
    internal static async Task<NewAnimationClipReview> InspectAsync(string root, NewAnimationClipRequest request,
        int capacity, IReadOnlySet<string> existing, CancellationToken token)
    {
        if (!Valid(request, capacity, existing))
            throw new InvalidDataException(EditorLocalization.Get("NewAnimationClipInvalid"));
        var assets = new List<NewAnimationClipAsset>(); long total = 0;
        foreach (var entry in request.Entries)
        {
            token.ThrowIfCancellationRequested();
            var data = await SceneSpriteSwap.ReadTargetAsync(root, entry);
            if ((total += data.Bytes.Length) > ByteLimit) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
            assets.Add(new(entry, data.Digest, data.Size));
        }
        SpriteFrameReference[] frames;
        if (request.Atlas)
        {
            var asset = assets.Single();
            if (!SpriteSheetImporter.IsValidGrid(asset.Size, request.Columns, request.Rows, capacity))
                throw new InvalidDataException(EditorLocalization.Get("SheetGridError"));
            frames = Enumerable.Range(0, request.Columns * request.Rows).Select(i =>
                new SpriteFrameReference(asset.Entry.RelativePath, TileSourceRect.FromGrid(asset.Size, request.Columns,
                    request.Rows, i % request.Columns, i / request.Columns))).ToArray();
        }
        else frames = assets.Select(asset => new SpriteFrameReference(asset.Entry.RelativePath)).ToArray();
        token.ThrowIfCancellationRequested();
        return new(request, assets.ToArray(), frames);
    }

    /// <summary>Publish only a fresh clip identity into the current library; preserve existing defaults and graph links.</summary>
    internal static (SceneAnimationLibrary Library, Guid Clip) Append(SceneAnimationLibrary? library, NewAnimationClipReview review)
    {
        var existing = (library?.Clips.Select(c => c.Name) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!Valid(review.Request, Capacity(library), existing) || review.Frames.Length == 0 ||
            review.Frames.Length > Capacity(library))
            throw new InvalidDataException(EditorLocalization.Get("NewAnimationClipChanged"));
        Guid id; do { id = Guid.NewGuid(); } while (library?.Find(id) is not null);
        var regions = review.Frames.Select(frame => frame.Region).ToArray();
        var clip = new NamedSpriteClip(id, review.Request.Name,
            new SceneSpriteAnimation(review.Frames.Select(frame => frame.Path).ToArray(), review.Request.Fps,
                review.Request.Loop, Regions: regions.Any(r => r.HasValue) ? regions : null));
        var result = library is null ? new SceneAnimationLibrary(id, [clip]) :
            library with { Clips = library.Clips.Append(clip).ToArray() };
        result.Validate();
        return (result, id);
    }
}
