using Avalonia;

namespace ProjectForge.Editor;

internal readonly record struct GroupAnimationCopyRequest(Guid Source, Guid Clip, bool WholeLibrary = false);
internal sealed record GroupAnimationCopyFrame(string Path, string Digest, PixelSize Size);
internal sealed record GroupAnimationCopyRow(Guid Id, string Name, string? ClipName, int ExistingCount, string? Blocked);
internal sealed record GroupAnimationCopyReview(GroupAnimationCopyRequest Request, GroupAnimationCopyFrame[] Frames, GroupAnimationCopyRow[] Rows)
{
    internal bool CanApply => Rows.Length > 0 && Rows.All(row => row.Blocked is null && row.ClipName is not null);
}

/// <summary>Append a single clip per target, never overwrite a local animation or copy graph identities.</summary>
internal static class GroupAnimationCopyPlan
{
    internal const int Limit = 64;
    private const int ImageLimit = 32;
    private const long ByteLimit = 64L * 1024 * 1024;

    /// <summary>Resolve an exact source and its clip from the current selected entity snapshots.</summary>
    internal static NamedSpriteClip SourceClip(ForgeSceneEntity[] selected, GroupAnimationCopyRequest request) =>
        selected.FirstOrDefault(e => e.Id == request.Source) is { } source &&
        SceneAnimationLibrary.Read(source)?.Find(request.Clip) is { } clip ? clip :
        throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));

    /// <summary>Choose a bounded, deterministic noncolliding display name without replacing a same-name clip.</summary>
    private static string CopyName(string name, SceneAnimationLibrary? target)
    {
        if (target is null || !target.Clips.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return name;
        for (int n = 2; n <= SceneAnimationLibrary.MaxClips + 1; n++)
        {
            string suffix = " (" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
            int width = Math.Min(name.Length, SceneAnimationLibrary.MaxName - suffix.Length);
            if (width < name.Length && char.IsHighSurrogate(name[width - 1])) width--;
            string candidate = name[..width].TrimEnd() + suffix;
            if (!target.Clips.Any(c => c.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase))) return candidate;
        }
        throw new InvalidDataException(EditorLocalization.Get("AnimationLibraryLimit"));
    }

    /// <summary>Review every target and verify actual frame bytes and atlas bounds once per unique path.</summary>
    internal static async Task<GroupAnimationCopyReview> InspectAsync(string root, ForgeSceneEntity[] selected,
        GroupAnimationCopyRequest request, IReadOnlySet<Guid> locked, IReadOnlySet<Guid> hidden, CancellationToken token)
    {
        if (selected.Length is < 2 or > Limit || selected.Select(e => e.Id).Distinct().Count() != selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupAnimationLimit"));
        if (request.WholeLibrary) return await InspectWholeAsync(root,selected,request,locked,hidden,token);
        var clip = SourceClip(selected, request);
        var rows = new List<GroupAnimationCopyRow>();
        foreach (var target in selected.Where(e => e.Id != request.Source))
        {
            var library = SceneAnimationLibrary.Read(target);
            string? blocked = locked.Contains(target.Id) || hidden.Contains(target.Id) ? "GroupAnimationProtected" :
                target.PrefabInstance is not null ? "GroupAnimationLinked" :
                !ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(target)) ? "GroupAnimationSprite" :
                library is not null && (library.Clips.Length >= SceneAnimationLibrary.MaxClips ||
                    library.Clips.Sum(c => c.Clip.Frames.Length) + clip.Clip.Frames.Length > SceneAnimationLibrary.MaxTotalFrames)
                    ? "AnimationLibraryLimit" : null;
            rows.Add(new(target.Id, target.Name, blocked is null ? CopyName(clip.Name, library) : null,
                library?.Clips.Length ?? 0, blocked));
        }
        Dictionary<string, GroupAnimationCopyFrame> images = new(StringComparer.Ordinal);
        long total = 0;
        foreach (var frame in clip.Clip.VisualFrames)
        {
            token.ThrowIfCancellationRequested();
            if (!images.TryGetValue(frame.Path, out var image))
            {
                if (images.Count >= ImageLimit) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
                var data = await SceneSpriteSwap.ReadTargetAsync(root, new(ProjectResourceKind.Sprite, Path.GetFileName(frame.Path), frame.Path));
                total += data.Bytes.Length;
                if (total > ByteLimit) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
                image = new(frame.Path, data.Digest, data.Size); images.Add(frame.Path, image);
            }
            if (frame.Region is { } crop && !crop.Fits(image.Size))
                throw new InvalidDataException(EditorLocalization.Format("GroupAnimationFrameInvalid", frame.Path));
        }
        token.ThrowIfCancellationRequested();
        return new(request, images.Values.ToArray(), rows.ToArray());
    }

    /// <summary>Resolve the exact source set, including all default/movement/completion identities.</summary>
    internal static SceneAnimationLibrary SourceLibrary(ForgeSceneEntity[] selected,GroupAnimationCopyRequest request) =>
        selected.SingleOrDefault(e=>e.Id==request.Source) is { } entity &&
        SceneAnimationLibrary.Read(entity) is { } library ? library :
        throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));

    /// <summary>Review complete sets for empty targets only; verify all source frames and each eligible target base image once.</summary>
    private static async Task<GroupAnimationCopyReview> InspectWholeAsync(string root,ForgeSceneEntity[] selected,
        GroupAnimationCopyRequest request,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,CancellationToken token)
    {
        if(request.Clip!=Guid.Empty||locked.Contains(request.Source)||hidden.Contains(request.Source))
            throw new InvalidDataException(EditorLocalization.Get("GroupAnimationProtected"));
        var source=SourceLibrary(selected,request);
        Dictionary<string,GroupAnimationCopyFrame?> images=new(StringComparer.Ordinal);
        long total=0;
        async Task<bool> Verify(SpriteFrameReference frame)
        {
            token.ThrowIfCancellationRequested();
            if(!images.TryGetValue(frame.Path,out var image))
            {
                if(images.Count>=ImageLimit)throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
                try
                {
                    var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(frame.Path),frame.Path));
                    total+=data.Bytes.Length;
                    image=new(frame.Path,data.Digest,data.Size);
                }
                catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
                {image=null;}
                if(total>ByteLimit)throw new InvalidDataException(EditorLocalization.Get("GroupAnimationFrameLimit"));
                images.Add(frame.Path,image);
            }
            return image is not null&&(frame.Region is not { } crop||crop.Fits(image.Size));
        }
        foreach(var frame in source.Clips.SelectMany(clip=>clip.Clip.VisualFrames))
            if(!await Verify(frame))throw new InvalidDataException(EditorLocalization.Format("GroupAnimationFrameInvalid",frame.Path));
        var rows=new List<GroupAnimationCopyRow>();
        foreach(var target in selected.Where(e=>e.Id!=request.Source))
        {
            token.ThrowIfCancellationRequested();
            var existing=SceneAnimationLibrary.Read(target);
            string? path=ForgeSceneSprite2D.ReadAssetPath(target);
            string? blocked=locked.Contains(target.Id)||hidden.Contains(target.Id)?"GroupAnimationProtected":
                target.PrefabInstance is not null?"GroupAnimationLinked":
                !ForgeSceneSprite2D.IsValidAssetPath(path)?"GroupAnimationSprite":
                existing is not null?"GroupAnimationWholeExisting":null;
            if(blocked is null&&!await Verify(new SpriteFrameReference(path!,SceneSpriteRegion.Read(target))))
                blocked="GroupAnimationWholeTargetAsset";
            rows.Add(new(target.Id,target.Name,blocked is null?source.Default.Name:null,existing?.Clips.Length??0,blocked));
        }
        token.ThrowIfCancellationRequested();
        return new(request,images.Values.OfType<GroupAnimationCopyFrame>().ToArray(),rows.ToArray());
    }

    /// <summary>Only a complete reviewed set can be cloned; each target gets its own independent internal identity map.</summary>
    private static ForgeSceneManifest ApplyWhole(ForgeSceneManifest scene,ForgeSceneEntity[] selected,GroupAnimationCopyReview review)
    {
        var source=SourceLibrary(selected,review.Request);
        var rows=review.Rows.ToDictionary(row=>row.Id);
        if(!selected.Where(e=>e.Id!=review.Request.Source).Select(e=>e.Id).ToHashSet().SetEquals(rows.Keys)||
            selected.Any(e=>!scene.Entities.Any(current=>ReferenceEquals(current,e))))
            throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
        var entities=scene.Entities.Select(entity=>
        {
            if(!rows.TryGetValue(entity.Id,out var row))return entity;
            if(!AnimationReusePlan.TargetAvailable(entity)||row.ExistingCount!=0||row.ClipName!=source.Default.Name)
                throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
            return AnimationReusePlan.Clone(source).Write(entity);
        }).ToArray();
        return scene with{Entities=entities};
    }

    /// <summary>Generate independent clip and marker IDs only after confirmation, keeping every existing target clip intact.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, ForgeSceneEntity[] selected, GroupAnimationCopyReview review)
    {
        if (!review.CanApply) return scene;
        if(review.Request.WholeLibrary)return ApplyWhole(scene,selected,review);
        var source = SourceClip(selected, review.Request);
        var rows = review.Rows.ToDictionary(row => row.Id);
        if (!selected.Where(e => e.Id != review.Request.Source).Select(e => e.Id).ToHashSet().SetEquals(rows.Keys) ||
            selected.Any(e => !scene.Entities.Any(current => ReferenceEquals(current, e))))
            throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
        var entities = scene.Entities.Select(entity =>
        {
            if (!rows.TryGetValue(entity.Id, out var row)) return entity;
            var library = SceneAnimationLibrary.Read(entity);
            if (entity.PrefabInstance is not null || row.ExistingCount != (library?.Clips.Length ?? 0) ||
                row.ClipName != CopyName(source.Name, library))
                throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
            var existingIds = library?.Clips.Select(c => c.Id).ToHashSet() ?? [];
            Guid clipId; do { clipId = Guid.NewGuid(); } while (!existingIds.Add(clipId));
            var markers = library?.Clips.SelectMany(c => c.Clip.Markers ?? []).OfType<AnimationFrameMarker>()
                .Select(m => m.Id).ToHashSet() ?? [];
            AnimationFrameMarker? FreshMarker(AnimationFrameMarker? marker)
            {
                if (marker is null) return null;
                Guid id; do { id = Guid.NewGuid(); } while (!markers.Add(id));
                return marker with { Id = id };
            }
            var copied = new NamedSpriteClip(clipId, row.ClipName!, source.Clip with
            {
                Frames = source.Clip.Frames.ToArray(), Regions = source.Clip.Regions?.ToArray(),
                Holds = source.Clip.Holds?.ToArray(), Markers = source.Clip.Markers?.Select(FreshMarker).ToArray()
            });
            var next = library is null ? new SceneAnimationLibrary(clipId, [copied]) :
                library with { Clips = library.Clips.Append(copied).ToArray() };
            return next.Write(entity);
        }).ToArray();
        return scene with { Entities = entities };
    }
}
