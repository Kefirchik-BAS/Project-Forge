using Avalonia;
using SkiaSharp;
using System.Security.Cryptography;
using System.Text.Json;
using System.Buffers;
#if FORGE_EDITOR_TEST
using System.Text.Json.Nodes;
#endif

namespace ProjectForge.Editor;

/// <summary>One reviewed base-sprite reference; a region mismatch blocks the entire proposed edit.</summary>
internal sealed record SpriteSwapRow(Guid Id, string Name, TileSourceRect? Region, string? Exclusion,
    Guid? ClipId = null, string? ClipName = null, int? FrameIndex = null)
{
    internal bool Eligible => Exclusion is null;
}

/// <summary>Exact destination image bytes and the complete current-scene object review.</summary>
internal sealed record SpriteSwapReview(ProjectResourceEntry Target, string Digest, PixelSize Size, byte[] Bytes, SpriteSwapRow[] Rows,
    bool IncludeAnimation = false)
{
    internal bool CanApply => Rows.Any(row => row.Eligible) && !Rows.Any(row => row.Exclusion == "SpriteSwapRegionBlocked");
}

/// <summary>Build and apply an explicit in-memory base-sprite substitution without changing files or component order.</summary>
internal static class SceneSpriteSwap
{
    /// <summary>Read one bounded, regular, currently available sprite and decode its actual reviewed bytes.</summary>
    internal static async Task<(byte[] Bytes, string Digest, PixelSize Size)> ReadTargetAsync(string root, ProjectResourceEntry target)
    {
        if (target.Kind != ProjectResourceKind.Sprite || !ProjectResourceCatalog.IsAvailable(root, target) ||
            ProjectSpritePath.Resolve(root, target.RelativePath) is not { } path)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        long length = input.Length;
        if (length is <= 0 or > 32L * 1024 * 1024)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        byte[] bytes = new byte[checked((int)length)];
        await input.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if (input.ReadByte() != -1 || input.Length != length || !ProjectResourceCatalog.IsAvailable(root, target))
            throw new IOException(EditorLocalization.Get("SpriteSwapChanged"));
        using var encoded = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(encoded) ?? throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        var info = codec.Info;
        if (info.Width is <= 0 or > 8192 || info.Height is <= 0 or > 8192 ||
            (long)info.Width * info.Height > 64_000_000)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        var outputInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888,
            info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var decoded = new SKBitmap(outputInfo);
        if (decoded.GetPixels() == IntPtr.Zero || codec.GetPixels(outputInfo, decoded.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        return (bytes, Convert.ToHexString(SHA256.HashData(bytes)), new PixelSize(info.Width, info.Height));
    }

    internal const int MaximumReferences = 32768;

    /// <summary>Review exact base and optional authored clip-frame references. Entire eligible crop mismatch blocks the review.</summary>
    internal static SpriteSwapRow[] Rows(ForgeSceneManifest scene, string source, PixelSize size, IReadOnlySet<Guid> fixedIds,
        IReadOnlySet<Guid> hiddenIds, bool includeAnimation = false)
    {
        var rows = new List<SpriteSwapRow>();
        void Add(SpriteSwapRow row)
        {
            if (rows.Count >= MaximumReferences) throw new InvalidDataException(EditorLocalization.Get("SpriteSwapReferenceLimit"));
            rows.Add(row);
        }
        foreach (var entity in scene.Entities)
        {
            bool baseMatch = ForgeSceneSprite2D.ReadAssetPath(entity) == source;
            if (!baseMatch && !includeAnimation) continue;
            var library = SceneAnimationLibrary.Read(entity);
            string? protection = fixedIds.Contains(entity.Id) || hiddenIds.Contains(entity.Id) ? "SpriteSwapProtected" :
                entity.PrefabInstance is not null ? "SpriteSwapLinked" :
                !includeAnimation && library is not null ? "SpriteSwapAnimated" : null;
            string? Reason(TileSourceRect? crop) => protection ?? (crop is { } region && !region.Fits(size) ? "SpriteSwapRegionBlocked" : null);
            if (baseMatch)
            {
                var region = SceneSpriteRegion.Read(entity);
                Add(new(entity.Id, entity.Name, region, Reason(region)));
            }
            if (!includeAnimation || library is null) continue;
            foreach (var clip in library.Clips)
                for (int i = 0; i < clip.Clip.Frames.Length; i++)
                    if (clip.Clip.Frames[i] == source)
                    {
                        var region = clip.Clip.FrameAt(i).Region;
                        Add(new(entity.Id, entity.Name, region, Reason(region),clip.Id,clip.Name,i));
                    }
        }
        return rows.ToArray();
    }

    /// <summary>Change only exact path tokens, preserving the existing legacy or named component schema and all non-frame payload fields.</summary>
    private static ForgeSceneEntity ReplaceAnimationPaths(ForgeSceneEntity entity, SpriteSwapRow[] rows, string source, string target)
    {
        var original=SceneAnimationLibrary.Read(entity)??throw Stale();
        if(rows.Any(row=>row.ClipId is not Guid clipId||row.FrameIndex is not int index||
            original.Find(clipId) is not {} clip||index<0||index>=clip.Clip.Frames.Length||
            clip.Clip.Frames[index]!=source||clip.Clip.FrameAt(index).Region!=row.Region||clip.Name!=row.ClipName)||
            rows.Select(row=>(row.ClipId,row.FrameIndex)).Distinct().Count()!=rows.Length)throw Stale();
        var changes=rows.GroupBy(row=>row.ClipId!.Value).ToDictionary(group=>group.Key,
            group=>group.Select(row=>row.FrameIndex!.Value).ToHashSet());
        var expected=original with{Clips=original.Clips.Select(clip=>!changes.TryGetValue(clip.Id,out var indices)?clip:
            clip with{Clip=clip.Clip with{Frames=clip.Clip.Frames.Select((path,index)=>indices.Contains(index)?target:path).ToArray()}}).ToArray()};
        var component=entity.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId);
        var data=new Dictionary<string,object?>(component.Data);
        if(component.SchemaVersion is 1 or 2 or 3)
            data["frames"]=expected.Default.Clip.Frames;
        else
        {
            // Initial and final strict library validation remain unchanged; only the bounded middle rewrite changes.
            if(component.Data.GetValueOrDefault("clips") is not JsonElement encoded)throw Stale();
            data["clips"]=RewriteNamedPaths(encoded,changes,source,target);
        }
        var result=entity with{Components=entity.Components.Select(c=>c.TypeId==SceneSpriteAnimation.TypeId?
            c with{Data=data}:c).ToArray()};
        var actual=SceneAnimationLibrary.Read(result)??throw Stale();
        if(actual.DefaultId!=expected.DefaultId||actual.MovingId!=expected.MovingId||
            actual.Clips.Length!=expected.Clips.Length||
            actual.Clips.Zip(expected.Clips).Any(pair=>pair.First.Id!=pair.Second.Id||pair.First.Name!=pair.Second.Name||
                pair.First.NextId!=pair.Second.NextId||!pair.First.Clip.SameAuthoredClip(pair.Second.Clip)))throw Stale();
        return result;
    }

    /// <summary>Copy validated JSON in original property/array order, replacing only reviewed exact frame strings.</summary>
    private static JsonElement RewriteNamedPaths(JsonElement encoded, Dictionary<Guid,HashSet<int>> changes, string source, string target)
    {
#if FORGE_EDITOR_TEST
        if(Environment.GetEnvironmentVariable("FORGE_DISABLE_SPRITE_SWAP_STREAM_REWRITE")=="1")
        {
            if(JsonNode.Parse(encoded.GetRawText()) is not JsonArray clips)throw Stale();
            foreach(var node in clips)
            {
                if(node is not JsonObject clip||!Guid.TryParse(clip["id"]?.GetValue<string>(),out Guid id)||
                    clip["frames"] is not JsonArray frames)throw Stale();
                if(!changes.TryGetValue(id,out var indices))continue;
                foreach(int index in indices)
                {
                    if(index<0||index>=frames.Count||frames[index]?.GetValue<string>()!=source)throw Stale();
                    frames[index]=JsonValue.Create(target);
                }
            }
            return JsonSerializer.SerializeToElement(clips);
        }
#endif
        if(encoded.ValueKind!=JsonValueKind.Array)throw Stale();
        var buffer=new ArrayBufferWriter<byte>();
        using(var writer=new Utf8JsonWriter(buffer))
        {
            writer.WriteStartArray();
            foreach(var clip in encoded.EnumerateArray())
            {
                if(clip.ValueKind!=JsonValueKind.Object||!clip.TryGetProperty("id",out var rawId)||
                    rawId.ValueKind!=JsonValueKind.String||!rawId.TryGetGuid(out var id)||
                    !clip.TryGetProperty("frames",out var frames)||frames.ValueKind!=JsonValueKind.Array)throw Stale();
                if(!changes.TryGetValue(id,out var indices)){clip.WriteTo(writer);continue;}
                if(indices.Any(index=>index<0||index>=frames.GetArrayLength()))throw Stale();
                writer.WriteStartObject();
                foreach(var property in clip.EnumerateObject())
                {
                    if(!property.NameEquals("frames")){property.WriteTo(writer);continue;}
                    writer.WritePropertyName("frames");writer.WriteStartArray();
                    int index=0;
                    foreach(var frame in frames.EnumerateArray())
                    {
                        if(indices.Contains(index))
                        {
                            if(frame.ValueKind!=JsonValueKind.String||frame.GetString()!=source)throw Stale();
                            writer.WriteStringValue(target);
                        }
                        else frame.WriteTo(writer);
                        index++;
                    }
                    writer.WriteEndArray();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        using var document=JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    private static InvalidDataException Stale()=>new(EditorLocalization.Get("SpriteSwapChanged"));

    /// <summary>Replace only the reviewed references, never assigning an independent animation, changing IDs or editing source files.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, string source, SpriteSwapReview review)
    {
        if (!review.CanApply || source == review.Target.RelativePath || !ForgeSceneSprite2D.IsValidAssetPath(review.Target.RelativePath))
            return scene;
        var groups=review.Rows.Where(row=>row.Eligible).GroupBy(row=>row.Id).ToDictionary(group=>group.Key,group=>group.ToArray());
        if(groups.Keys.Any(id=>!scene.Entities.Any(e=>e.Id==id)))throw Stale();
        var entities=scene.Entities.Select(entity=>
        {
            if(!groups.TryGetValue(entity.Id,out var rows))return entity;
            if(entity.PrefabInstance is not null)throw Stale();
            var bases=rows.Where(row=>row.ClipId is null).ToArray();
            if(bases.Length>1||bases.Length==1&&(ForgeSceneSprite2D.ReadAssetPath(entity)!=source||
                SceneSpriteRegion.Read(entity)!=bases[0].Region))throw Stale();
            var next=bases.Length==0?entity:entity with{Components=entity.Components.Select(component=>component.TypeId!="forge.sprite2d"?component:
                component with{Data=new(component.Data){["asset_path"]=review.Target.RelativePath}}).ToArray()};
            var frames=rows.Where(row=>row.ClipId.HasValue).ToArray();
            if(frames.Length==0)return next;
            if(!review.IncludeAnimation)throw Stale();
            return ReplaceAnimationPaths(next,frames,source,review.Target.RelativePath);
        }).ToArray();
        return scene with{Entities=entities};
    }
}
