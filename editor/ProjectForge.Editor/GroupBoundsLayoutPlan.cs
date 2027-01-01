using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Use one explicit geometric source for the entire selection; no inferred mixed bounds.</summary>
internal enum GroupBoundsSource { Sprite, Collider }
internal enum GroupBoundsOperation { Left, CenterX, Right, Top, CenterY, Bottom, GapX, GapY }
internal sealed record GroupBoundsRequest(GroupBoundsSource Source,GroupBoundsOperation Operation)
{
    internal bool IsValid=>Enum.IsDefined(Source)&&Enum.IsDefined(Operation);
}

/// <summary>Axis-aligned world envelope before viewport zoom, with exact separately recorded minimum and maximum.</summary>
internal readonly record struct GroupWorldBounds(double Left,double Top,double Right,double Bottom)
{
    internal double Width=>Right-Left;
    internal double Height=>Bottom-Top;
    internal double CenterX=>Left+Width/2;
    internal double CenterY=>Top+Height/2;
    internal bool IsValid=>double.IsFinite(Left)&&double.IsFinite(Top)&&double.IsFinite(Right)&&double.IsFinite(Bottom)&&double.IsFinite(Width)&&double.IsFinite(Height)&&Width>0&&Height>0;
    internal GroupWorldBounds Move(double x,double y)=>new(Left+x,Top+y,Right+x,Bottom+y);
    internal bool Contains(GroupWorldBounds other)
    {
        double epsilon=Math.Max(1,Math.Max(Width,Height))*1e-10;
        return other.Left>=Left-epsilon&&other.Right<=Right+epsilon&&other.Top>=Top-epsilon&&other.Bottom<=Bottom+epsilon;
    }

    /// <summary>Project the actual rotated rectangle including scaled local center offset.</summary>
    internal static GroupWorldBounds Project(ForgeTransform2D pose,double width,double height,double offsetX=0,double offsetY=0)
    {
        double radians=pose.RotationDegrees*Math.PI/180;
        var (sin,cos)=Math.SinCos(radians);
        double centerX=pose.PositionX+cos*offsetX*pose.ScaleX-sin*offsetY*pose.ScaleY;
        double centerY=pose.PositionY+sin*offsetX*pose.ScaleX+cos*offsetY*pose.ScaleY;
        double halfW=(Math.Abs(cos)*width*pose.ScaleX+Math.Abs(sin)*height*pose.ScaleY)/2;
        double halfH=(Math.Abs(sin)*width*pose.ScaleX+Math.Abs(cos)*height*pose.ScaleY)/2;
        return new(centerX-halfW,centerY-halfH,centerX+halfW,centerY+halfH);
    }

    /// <summary>Use the exact authoring collider's oriented axes, center and half extents.</summary>
    internal static GroupWorldBounds FromWorldBox(WorldBox b)
    {
        double x=Math.Abs(b.U.X)*b.HalfX+Math.Abs(b.V.X)*b.HalfY;
        double y=Math.Abs(b.U.Y)*b.HalfX+Math.Abs(b.V.Y)*b.HalfY;
        return new(b.Center.X-x,b.Center.Y-y,b.Center.X+x,b.Center.Y+y);
    }
}

internal sealed record GroupBoundsTarget(Guid Id,string Name,ForgeTransform2D Before,GroupWorldBounds? Bounds,string? Blocked,
    string? Asset=null,string? Digest=null,PixelSize? Pixels=null,TileSourceRect? Region=null,GroupWorldBounds? ColliderBounds=null);

internal sealed record GroupBoundsRow(GroupBoundsTarget Target,ForgeTransform2D? After,GroupWorldBounds? AfterBounds,string? Blocked)
{
    internal bool Changed=>Blocked is null&&After is {} pose&&Target.Before!=pose;
}

internal sealed record GroupBoundsReview(GroupBoundsRequest Request,GroupBoundsRow[] Rows,double? Gap,string? Error)
{
    internal bool CanApply=>Error is null&&Rows.Any(row=>row.Changed)&&Rows.All(row=>row.Blocked is null);
}

/// <summary>Review bounds without writing scenes, then align/distribute only independent object origins.</summary>
internal static class GroupBoundsLayoutPlan
{
    internal const int Limit=256;
    private const int ImageLimit=32;
    private const long ByteLimit=64L*1024*1024;

    /// <summary>Resolve real source bytes only for sprite bounds; rectangular collider bounds require no image reads.</summary>
    internal static async Task<GroupBoundsTarget[]> PrepareAsync(string root,ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        GroupBoundsSource source,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden,CancellationToken token)
    {
        if(!Enum.IsDefined(source)||selected.Length is <2 or >Limit)
            throw new InvalidDataException(EditorLocalization.Get("GroupBoundsInvalid"));
        var prepared=GroupVariationPlan.Prepare(scene,selected,hidden.Concat(locked).ToHashSet());
        var images=new Dictionary<string,(string Digest,PixelSize Size)?>(StringComparer.Ordinal);
        long total=0;
        var rows=new List<GroupBoundsTarget>();
        foreach(var entity in selected)
        {
            token.ThrowIfCancellationRequested();
            var target=prepared[rows.Count];var pose=target.Before;
            string? blocked=target.Blocked;
            SceneBox2D? box=null;
            GroupWorldBounds? collider=null;
            if(blocked is null)
            {
                if(!InspectorTransformRules.IsValid(pose)||!double.IsFinite(pose.RotationDegrees*Math.PI/180))
                    blocked="GroupBoundsRange";
                else if(SceneAnimationLibrary.Read(entity) is not null)blocked="GroupBoundsAnimated";
                else
                {
                    box=SceneBox2D.Read(entity);
                    if(box?.Mask is not null)blocked="GroupBoundsMasked";
                    else if(box is {} b)
                    {
                        var projected=GroupWorldBounds.FromWorldBox(b.Parts(pose).Single());
                        if(!projected.IsValid)blocked="GroupBoundsRange";
                        else collider=projected;
                    }
                }
            }
            if(blocked is not null)
            {rows.Add(new(entity.Id,entity.Name,pose,null,blocked,ColliderBounds:collider));continue;}
            if(source==GroupBoundsSource.Collider)
            {
                rows.Add(new(entity.Id,entity.Name,pose,collider,collider.HasValue?null:"GroupBoundsMissingCollider",ColliderBounds:collider));
                continue;
            }

            string? asset=ForgeSceneSprite2D.ReadAssetPath(entity);
            var region=SceneSpriteRegion.Read(entity);
            if(asset is null||!ForgeSceneSprite2D.IsValidAssetPath(asset))
            {rows.Add(new(entity.Id,entity.Name,pose,null,"GroupBoundsMissingSprite",asset,Region:region,ColliderBounds:collider));continue;}
            if(!images.TryGetValue(asset,out var image))
            {
                if(images.Count>=ImageLimit)throw new InvalidDataException(EditorLocalization.Get("GroupBoundsImageLimit"));
                try
                {
                    var data=await SceneSpriteSwap.ReadTargetAsync(root,new(ProjectResourceKind.Sprite,Path.GetFileName(asset),asset));
                    total+=data.Bytes.Length;image=(data.Digest,data.Size);
                }
                catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {image=null;}
                if(total>ByteLimit)throw new InvalidDataException(EditorLocalization.Get("GroupBoundsImageLimit"));
                images.Add(asset,image);
            }
            if(image is not {} valid||region is {} crop&&!crop.Fits(valid.Size))
            {rows.Add(new(entity.Id,entity.Name,pose,null,"GroupBoundsMissingSprite",asset,Region:region,ColliderBounds:collider));continue;}
            var basis=SpritePreviewGeometry.BaseSize(region is {} r?new PixelSize(r.Width,r.Height):valid.Size);
            var bounds=GroupWorldBounds.Project(pose,basis.Width,basis.Height);
            if(!bounds.IsValid)blocked="GroupBoundsRange";
            // Avoid silently proposing visual spacing that leaves any collision envelope outside the reviewed rectangle.
            else if(collider is {} physical&&!bounds.Contains(physical))blocked="GroupBoundsColliderOutside";
            rows.Add(new(entity.Id,entity.Name,pose,bounds,blocked,asset,valid.Digest,valid.Size,region,collider));
        }
        token.ThrowIfCancellationRequested();return rows.ToArray();
    }

    /// <summary>Align to the group envelope or distribute actual intervals while preserving the original extreme objects.</summary>
    internal static GroupBoundsReview Review(GroupBoundsTarget[] targets,GroupBoundsRequest request)
    {
        if(!request.IsValid||targets.Length is <2 or >Limit||targets.Select(t=>t.Id).Distinct().Count()!=targets.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupBoundsInvalid"));
        GroupBoundsReview Stop(string error)=>new(request,targets.Select(t=>new GroupBoundsRow(t,null,null,t.Blocked)).ToArray(),null,error);
        if(targets.Any(t=>t.Blocked is not null||t.Bounds?.IsValid!=true))return Stop("GroupBoundsBlocked");
        bool horizontal=request.Operation is GroupBoundsOperation.Left or GroupBoundsOperation.CenterX or GroupBoundsOperation.Right or GroupBoundsOperation.GapX;
        bool distribute=request.Operation is GroupBoundsOperation.GapX or GroupBoundsOperation.GapY;
        double Min(GroupWorldBounds b)=>horizontal?b.Left:b.Top;
        double Max(GroupWorldBounds b)=>horizontal?b.Right:b.Bottom;
        double Center(GroupWorldBounds b)=>horizontal?b.CenterX:b.CenterY;
        double Width(GroupWorldBounds b)=>horizontal?b.Width:b.Height;
        double low=targets.Min(t=>Min(t.Bounds!.Value)),high=targets.Max(t=>Max(t.Bounds!.Value));
        double span=high-low;
        double epsilon=Math.Max(1,span)*1e-10;
        if(!double.IsFinite(span)||span<=0)return Stop("GroupBoundsRange");
        var delta=new Dictionary<Guid,double>();
        double? gap=null;
        if(distribute)
        {
            if(targets.Length<3)return Stop("GroupBoundsNeedThree");
            var ordered=targets.OrderBy(t=>Center(t.Bounds!.Value)).ThenBy(t=>Min(t.Bounds!.Value)).ThenBy(t=>t.Id).ToArray();
            // The first and last actual intervals must own both outer boundaries. Otherwise this order is ambiguous.
            if(Min(ordered[0].Bounds!.Value)!=low||Max(ordered[^1].Bounds!.Value)!=high)
                return Stop("GroupBoundsAmbiguous");
            double remaining=span-ordered.Sum(t=>Width(t.Bounds!.Value));
            if(!double.IsFinite(remaining)||remaining < -epsilon)return Stop("GroupBoundsNoRoom");
            gap=Math.Max(0,remaining)/(ordered.Length-1);
            double cursor=low;
            for(int i=0;i<ordered.Length;i++)
            {
                var t=ordered[i];var b=t.Bounds!.Value;
                delta.Add(t.Id,i==0||i==ordered.Length-1?0:cursor-Min(b));
                cursor+=Width(b)+gap.Value;
            }
        }
        else
        {
            foreach(var t in targets)
            {
                var b=t.Bounds!.Value;
                delta.Add(t.Id,request.Operation switch
                {
                    GroupBoundsOperation.Left or GroupBoundsOperation.Top=>low-Min(b),
                    GroupBoundsOperation.Right or GroupBoundsOperation.Bottom=>high-Max(b),
                    _=>low+span/2-Center(b)
                });
            }
        }

        var rows=new List<GroupBoundsRow>();
        foreach(var t in targets)
        {
            var before=t.Before;double move=delta[t.Id];
            var pose=horizontal?before with{PositionX=before.PositionX+move}:before with{PositionY=before.PositionY+move};
            if(!InspectorTransformRules.IsValid(pose))return Stop("GroupBoundsRange");
            var final=t.Bounds!.Value.Move(pose.PositionX-before.PositionX,pose.PositionY-before.PositionY);
            if(!final.IsValid||Min(final)<low-epsilon||Max(final)>high+epsilon)return Stop("GroupBoundsRange");
            rows.Add(new(t,pose,final,null));
        }
        if(distribute)
        {
            var ordered=rows.OrderBy(r=>Min(r.AfterBounds!.Value)).ThenBy(r=>r.Target.Id).ToArray();
            for(int i=1;i<ordered.Length;i++)
            {
                double actual=Min(ordered[i].AfterBounds!.Value)-Max(ordered[i-1].AfterBounds!.Value);
                if(actual < -epsilon||Math.Abs(actual-gap!.Value)>epsilon)return Stop("GroupBoundsRange");
            }
        }
        return new(request,rows.ToArray(),gap,null);
    }

    /// <summary>Commit only exact reviewed positions; preserve transforms' component slots and unrelated authored keys.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,GroupBoundsReview review)
    {
        if(!review.CanApply)return scene;
        var changes=review.Rows.Where(r=>r.Changed).ToDictionary(r=>r.Target.Id);
        if(scene.Entities.Count(e=>changes.TryGetValue(e.Id,out var row)&&ForgeSceneTransform2D.Read(e)==row.Target.Before)!=changes.Count)
            throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
        ForgeSceneEntity Edit(ForgeSceneEntity entity)
        {
            if(!changes.TryGetValue(entity.Id,out var row))return entity;
            var pose=row.After!.Value;
            if(pose!=(row.Target.Before with{PositionX=pose.PositionX,PositionY=pose.PositionY})||!InspectorTransformRules.IsValid(pose))
                throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            var old=entity.Components.SingleOrDefault(c=>c.TypeId=="forge.transform2d");
            if(old is null)return ForgeSceneTransform2D.Write(entity,pose);
            var data=new Dictionary<string,object?>(old.Data);
            if(pose.PositionX!=row.Target.Before.PositionX)data["position_x"]=pose.PositionX;
            if(pose.PositionY!=row.Target.Before.PositionY)data["position_y"]=pose.PositionY;
            var next=entity with{Components=entity.Components.Select(c=>ReferenceEquals(c,old)?old with{Data=data}:c).ToArray()};
            if(ForgeSceneTransform2D.Read(next)!=pose)throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            return next;
        }
        return scene with{Entities=scene.Entities.Select(Edit).ToArray()};
    }
}
