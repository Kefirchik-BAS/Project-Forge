using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Four explicit nominal world-size operations; dimensions exclude rotation and transparent margins are not cropped.</summary>
internal enum GroupSpriteSizeMode { Width, Height, Fit, Exact }

internal sealed record GroupSpriteSizeRequest(GroupSpriteSizeMode Mode,double Width,double Height,bool OriginalAspect)
{
    internal bool UsesWidth=>Mode!=GroupSpriteSizeMode.Height;
    internal bool UsesHeight=>Mode!=GroupSpriteSizeMode.Width;
    internal bool IsValid=>Enum.IsDefined(Mode)&&(!UsesWidth||double.IsFinite(Width)&&Width is >0 and <=20000)&&
        (!UsesHeight||double.IsFinite(Height)&&Height is >0 and <=20000);
}

internal sealed record GroupSpriteSizeTarget(Guid Id,string Name,ForgeTransform2D Before,string? Blocked,
    string? Asset=null,string? Digest=null,PixelSize? Pixels=null,TileSourceRect? Region=null,Size? Basis=null);

internal sealed record GroupSpriteSizeRow(GroupSpriteSizeTarget Target,ForgeTransform2D? After,string? Blocked)
{
    internal bool Changed=>Blocked is null&&After is {} pose&&Target.Before!=pose;
    internal Size? BeforeSize=>Target.Basis is {} basis?new Size(basis.Width*Target.Before.ScaleX,basis.Height*Target.Before.ScaleY):null;
    internal Size? AfterSize=>After is {} after&&Target.Basis is {} basis?new Size(basis.Width*after.ScaleX,basis.Height*after.ScaleY):null;
}

internal sealed record GroupSpriteSizeReview(GroupSpriteSizeRequest Request,GroupSpriteSizeRow[] Rows)
{
    internal bool CanApply=>Rows.Any(row=>row.Changed)&&Rows.All(row=>row.Blocked is null);
}

/// <summary>Resolve exact sprite/atlas dimensions once per source. Only independent authored transforms are eligible.</summary>
internal static class GroupSpriteSizePlan
{
    internal const int Limit=256;
    private const int ImageLimit=32;
    private const long ByteLimit=64L*1024*1024;

    internal static async Task<GroupSpriteSizeTarget[]> PrepareAsync(string root,ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,CancellationToken token)
    {
        if(selected.Length is <2 or >Limit)throw new InvalidDataException(EditorLocalization.Get("GroupSpriteSizeInvalid"));
        // Parent/child and both participants of a physical joint have dependent world geometry; never infer it.
        var protectedIds=hidden.Concat(locked).ToHashSet();
        var prepared=GroupVariationPlan.Prepare(scene,selected,protectedIds);
        var images=new Dictionary<string,(string Digest,PixelSize Size)?>(StringComparer.Ordinal);
        long total=0;
        var rows=new List<GroupSpriteSizeTarget>();
        foreach(var entity in selected)
        {
            token.ThrowIfCancellationRequested();
            var target=prepared[rows.Count];
            string? blocked=target.Blocked;
            string? asset=ForgeSceneSprite2D.ReadAssetPath(entity);
            TileSourceRect? region=null;
            if(blocked is null)
            {
                if(SceneAnimationLibrary.Read(entity) is not null)blocked="GroupSpriteSizeAnimated";
                else if(asset is null||!ForgeSceneSprite2D.IsValidAssetPath(asset))blocked="GroupSpriteSizeMissing";
                else region=SceneSpriteRegion.Read(entity);
            }
            if(blocked is not null||asset is null)
            {
                rows.Add(new(entity.Id,entity.Name,target.Before,blocked??"GroupSpriteSizeMissing",asset,Region:region));
                continue;
            }
            if(!images.TryGetValue(asset,out var image))
            {
                if(images.Count>=ImageLimit)throw new InvalidDataException(EditorLocalization.Get("GroupSpriteSizeImageLimit"));
                try
                {
                    var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(asset),asset));
                    total+=data.Bytes.Length;image=(data.Digest,data.Size);
                }
                catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {image=null;}
                if(total>ByteLimit)throw new InvalidDataException(EditorLocalization.Get("GroupSpriteSizeImageLimit"));
                images.Add(asset,image);
            }
            if(image is not {} valid||region is {} crop&&!crop.Fits(valid.Size))
            {
                rows.Add(new(entity.Id,entity.Name,target.Before,"GroupSpriteSizeMissing",asset,Region:region));
                continue;
            }
            var basis=SpritePreviewGeometry.BaseSize(region is {} r?new PixelSize(r.Width,r.Height):valid.Size);
            if(!InspectorTransformRules.IsValid(target.Before)||basis.Width<=0||basis.Height<=0||
                !double.IsFinite(basis.Width)||!double.IsFinite(basis.Height))
                blocked="GroupSpriteSizeRange";
            rows.Add(new(entity.Id,entity.Name,target.Before,blocked,asset,valid.Digest,valid.Size,region,basis));
        }
        token.ThrowIfCancellationRequested();
        return rows.ToArray();
    }

    /// <summary>Calculate only scale fields in nominal world units; leave origins, angles and all component payloads unchanged.</summary>
    internal static GroupSpriteSizeReview Review(GroupSpriteSizeTarget[] targets,GroupSpriteSizeRequest request)
    {
        if(!request.IsValid||targets.Length is <2 or >Limit||targets.Select(row=>row.Id).Distinct().Count()!=targets.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupSpriteSizeInvalid"));
        var rows=new List<GroupSpriteSizeRow>(targets.Length);
        foreach(var target in targets)
        {
            string? blocked=target.Blocked;
            ForgeTransform2D? after=null;
            if(blocked is null&&target.Basis is {} basis)
            {
                var before=target.Before;
                double sx,sy;
                if(request.Mode==GroupSpriteSizeMode.Exact)
                {sx=request.Width/basis.Width;sy=request.Height/basis.Height;}
                else
                {
                    // Independent source scale gives natural aspect; the default retains current authored stretching.
                    double originalX=request.OriginalAspect?1:before.ScaleX,originalY=request.OriginalAspect?1:before.ScaleY;
                    double w=basis.Width*originalX,h=basis.Height*originalY;
                    double factor=request.Mode switch
                    {
                        GroupSpriteSizeMode.Width=>request.Width/w,
                        GroupSpriteSizeMode.Height=>request.Height/h,
                        _=>Math.Min(request.Width/w,request.Height/h)
                    };
                    sx=originalX*factor;sy=originalY*factor;
                }
                var pose=before with{ScaleX=sx,ScaleY=sy};
                if(!InspectorTransformRules.IsValid(pose))blocked="GroupSpriteSizeRange";
                else after=pose;
            }
            if(blocked is null&&after is null)blocked="GroupSpriteSizeMissing";
            rows.Add(new(target,after,blocked));
        }
        return new(request,rows.ToArray());
    }

    /// <summary>Retain exact component slots and unrelated authored keys; add a transform only when none exists.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,GroupSpriteSizeReview review)
    {
        if(!review.CanApply)return scene;
        var changes=review.Rows.Where(r=>r.Changed).ToDictionary(r=>r.Target.Id);
        if(scene.Entities.Count(entity=>changes.TryGetValue(entity.Id,out var row)&&ForgeSceneTransform2D.Read(entity)==row.Target.Before)!=changes.Count)
            throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
        ForgeSceneEntity Edit(ForgeSceneEntity entity)
        {
            if(!changes.TryGetValue(entity.Id,out var row))return entity;
            var pose=row.After!.Value;
            if(pose!=(row.Target.Before with{ScaleX=pose.ScaleX,ScaleY=pose.ScaleY})||!InspectorTransformRules.IsValid(pose))
                throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            var old=entity.Components.SingleOrDefault(component=>component.TypeId=="forge.transform2d");
            if(old is null)return ForgeSceneTransform2D.Write(entity,pose);
            var modified=old with{Data=new(old.Data){["scale_x"]=pose.ScaleX,["scale_y"]=pose.ScaleY}};
            var next=entity with{Components=entity.Components.Select(component=>ReferenceEquals(component,old)?modified:component).ToArray()};
            if(ForgeSceneTransform2D.Read(next)!=pose)throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            return next;
        }
        return scene with{Entities=scene.Entities.Select(Edit).ToArray()};
    }
}
