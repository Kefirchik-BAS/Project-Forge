using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Explicit scope: create only, refit existing shapes only, or do both.</summary>
internal enum GroupColliderScope { Missing, Existing, Both }

/// <summary>New shapes can use a fixed size; refitting always uses each exact sprite's local dimensions.</summary>
internal readonly record struct GroupColliderRequest(bool FitSprite, double Width, double Height, int Layer,
    GroupColliderScope Scope = GroupColliderScope.Missing)
{
    internal bool IsValid => Layer is >= 1 and <= 8 && Enum.IsDefined(Scope) &&
        (Scope == GroupColliderScope.Missing || FitSprite) && (FitSprite ||
        double.IsFinite(Width) && double.IsFinite(Height) && Width is >= 0.1 and <= 20000 && Height is >= 0.1 and <= 20000);
}

internal sealed record GroupColliderRow(Guid Id, string Name, SceneBox2D? Box, bool Existing, string? Blocked,
    string? Asset = null, string? Digest = null, PixelSize? Pixels = null, TileSourceRect? Region = null, SceneBox2D? Previous = null);
internal sealed record GroupColliderReview(GroupColliderRequest Request, GroupColliderRow[] Rows)
{
    internal bool CanApply => Rows.Any(row => row.Box.HasValue) && Rows.All(row => row.Blocked is null);
}

/// <summary>Review new or refitted rectangles; never remove a mask or change existing physics and trigger properties.</summary>
internal static class GroupColliderPlan
{
    internal const int Limit = 256;
    private const int ImageLimit = 32;
    private const long ByteLimit = 64L * 1024 * 1024;

    /// <summary>Fit identical direct sprite assets once, using strict actual bytes and the exact atlas crop per object.</summary>
    internal static async Task<GroupColliderReview> InspectAsync(string root, ForgeSceneEntity[] entities,
        GroupColliderRequest request, IReadOnlySet<Guid> locked, IReadOnlySet<Guid> hidden, CancellationToken token)
    {
        if (!request.IsValid || entities.Length is < 2 or > Limit || entities.Select(e=>e.Id).Distinct().Count()!=entities.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupColliderInvalid"));
        Dictionary<string, (string Digest, PixelSize Size)?> images = new(StringComparer.Ordinal);
        long bytes = 0;
        var rows = new List<GroupColliderRow>();
        foreach (var entity in entities)
        {
            token.ThrowIfCancellationRequested();
            var before=SceneBox2D.Read(entity);
            bool existing=before.HasValue;
            string? blocked = locked.Contains(entity.Id) || hidden.Contains(entity.Id) ? "GroupColliderProtected" :
                entity.PrefabInstance is not null ? "GroupColliderLinked" : null;
            bool applicable=existing?request.Scope!=GroupColliderScope.Missing:request.Scope!=GroupColliderScope.Existing;
            if(!applicable||blocked is not null)
            { rows.Add(new(entity.Id,entity.Name,null,existing,blocked,Previous:before)); continue; }
            if(before?.Mask is not null)
            { rows.Add(new(entity.Id,entity.Name,null,true,"GroupColliderRefitMask",Previous:before)); continue; }
            if (!request.FitSprite)
            {
                rows.Add(new(entity.Id, entity.Name, new SceneBox2D(request.Width, request.Height, Layer: request.Layer), false, null));
                continue;
            }

            string? asset = ForgeSceneSprite2D.ReadAssetPath(entity);
            var region = SceneSpriteRegion.Read(entity);
            if (SceneAnimationLibrary.Read(entity) is not null)
            { rows.Add(new(entity.Id, entity.Name, null, existing, "GroupColliderAnimated", asset, Region: region, Previous:before)); continue; }
            if (asset is null || !ForgeSceneSprite2D.IsValidAssetPath(asset))
            { rows.Add(new(entity.Id, entity.Name, null, existing, "GroupColliderSpriteMissing", asset, Region: region, Previous:before)); continue; }
            if (!images.TryGetValue(asset, out var image))
            {
                if (images.Count >= ImageLimit)
                    throw new InvalidDataException(EditorLocalization.Get("GroupColliderImageLimit"));
                try
                {
                    var data = await SceneSpriteSwap.ReadTargetAsync(root, new(ProjectResourceKind.Sprite, Path.GetFileName(asset), asset));
                    bytes += data.Bytes.Length;
                    image = (data.Digest, data.Size);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                { image = null; }
                if (bytes > ByteLimit) throw new InvalidDataException(EditorLocalization.Get("GroupColliderImageLimit"));
                images.Add(asset, image);
            }
            if (image is not { } valid || region is { } crop && !crop.Fits(valid.Size))
            { rows.Add(new(entity.Id, entity.Name, null, existing, "GroupColliderSpriteMissing", asset, Region: region, Previous:before)); continue; }
            var pixels = region is { } r ? new PixelSize(r.Width, r.Height) : valid.Size;
            var dimensions = SpritePreviewGeometry.BaseSize(pixels);
            if (dimensions.Width < 0.1 || dimensions.Height < 0.1)
            { rows.Add(new(entity.Id, entity.Name, null, existing, "GroupColliderSpriteMissing", asset, Region: region, Previous:before)); continue; }
            var shape=before is {} box?box with{Width=dimensions.Width,Height=dimensions.Height,OffsetX=0,OffsetY=0}:
                new SceneBox2D(dimensions.Width,dimensions.Height,Layer:request.Layer);
            rows.Add(new(entity.Id,entity.Name,shape==before?null:shape,existing,null,asset,valid.Digest,valid.Size,region,before));
        }
        token.ThrowIfCancellationRequested();
        return new(request, rows.ToArray());
    }

    /// <summary>Revalidate every reviewed geometry and retain existing component schema, slot and exact unrelated fields.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, GroupColliderReview review)
    {
        if (!review.CanApply) return scene;
        var changes=review.Rows.Where(row=>row.Box.HasValue).ToDictionary(row=>row.Id);
        if(scene.Entities.Count(e=>changes.TryGetValue(e.Id,out var row)&&SceneBox2D.Read(e)==row.Previous)==changes.Count)
        {
            ForgeSceneEntity Edit(ForgeSceneEntity entity)
            {
                if(!changes.TryGetValue(entity.Id,out var row))return entity;
                var shape=row.Box!.Value;
                if(row.Previous is not {} before)return SceneBox2D.Write(entity,shape);
                if(before.Mask is not null||shape!=(before with{Width=shape.Width,Height=shape.Height,OffsetX=0,OffsetY=0}))
                    throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
                var component=entity.Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
                var data=new Dictionary<string,object?>(component.Data){["width"]=shape.Width,["height"]=shape.Height};
                if(component.SchemaVersion>=2){data["offset_x"]=shape.OffsetX;data["offset_y"]=shape.OffsetY;}
                var edited=entity with{Components=entity.Components.Select(c=>ReferenceEquals(c,component)?component with{Data=data}:c).ToArray()};
                if(SceneBox2D.Read(edited)!=shape)throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
                return edited;
            }
            return scene with{Entities=scene.Entities.Select(Edit).ToArray()};
        }
        throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
    }
}
