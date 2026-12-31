namespace ProjectForge.Editor;

/// <summary>Independent maximum deltas, with a uniform scale factor to preserve each object's aspect ratio.</summary>
internal sealed record GroupVariationRequest(uint Seed,double X,double Y,double Angle,double ScalePercent);

internal sealed record GroupVariationRow(Guid Id,string Name,ForgeTransform2D Before,ForgeTransform2D? After,string? Blocked)
{
    internal bool Changed=>Blocked is null&&After is {} pose&&Before!=pose;
}
internal sealed record GroupVariationTarget(Guid Id,string Name,ForgeTransform2D Before,string? Blocked);
internal sealed record GroupVariationReview(GroupVariationRow[] Rows,Dictionary<Guid,ForgeTransform2D> Changes)
{
    internal int Skipped=>Rows.Count(row=>row.Blocked is not null);
}

/// <summary>Deterministic independent-object variation; never changes parent/joint relations or asset data.</summary>
internal static class GroupVariationPlan
{
    internal const int Limit=256;

    /// <summary>A stable per-object/field signed value in [-1,1], independent of list order or runtime Random.</summary>
    internal static double Unit(Guid id,uint seed,int axis)
    {
        unchecked
        {
            Span<byte> bytes=stackalloc byte[16];id.TryWriteBytes(bytes);
            uint hash=2166136261u^seed;
            foreach(byte value in bytes){hash^=value;hash*=16777619u;}
            hash^=(uint)(axis+1)*0x9E3779B9u;
            hash^=hash>>16;hash*=0x7FEB352Du;hash^=hash>>15;hash*=0x846CA68Bu;hash^=hash>>16;
            return hash/(double)uint.MaxValue*2-1;
        }
    }

    /// <summary>Resolve both incoming and outgoing dependencies once against the immutable scene snapshot.</summary>
    internal static GroupVariationTarget[] Prepare(ForgeSceneManifest scene,ForgeSceneEntity[] selected,IReadOnlySet<Guid> hidden)
    {
        if(selected.Length is <2 or >Limit||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupVariationInvalid"));
        var actual=scene.Entities.ToDictionary(e=>e.Id);
        if(selected.Any(e=>!actual.TryGetValue(e.Id,out var entity)||!ReferenceEquals(e,entity)))
            throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
        var parents=scene.Entities.Where(e=>e.ParentId.HasValue).Select(e=>e.ParentId!.Value).ToHashSet();
        var joints=new HashSet<Guid>();
        foreach(var entity in scene.Entities)
            if(SceneDistanceJoint2D.Read(entity) is {} joint){joints.Add(entity.Id);joints.Add(joint.Target);}
        return selected.Select(entity=>new GroupVariationTarget(entity.Id,entity.Name,ForgeSceneTransform2D.Read(entity),
            hidden.Contains(entity.Id)?"GroupVariationProtected":entity.PrefabInstance is not null?"GroupVariationLinked":
            entity.ParentId.HasValue||parents.Contains(entity.Id)?"GroupVariationHierarchy":joints.Contains(entity.Id)?"GroupVariationJoint":null)).ToArray();
    }

    /// <summary>Recompute only the exact captured selected objects while preview inputs change.</summary>
    internal static GroupVariationReview Review(GroupVariationTarget[] targets,GroupVariationRequest request)
    {
        if(targets.Length is <2 or >Limit||targets.Select(e=>e.Id).Distinct().Count()!=targets.Length||
            new[]{request.X,request.Y,request.Angle,request.ScalePercent}.Any(v=>!double.IsFinite(v))||
            request.X is <0 or >10000||request.Y is <0 or >10000||request.Angle is <0 or >180||request.ScalePercent is <0 or >90)
            throw new InvalidDataException(EditorLocalization.Get("GroupVariationInvalid"));
        var rows=new List<GroupVariationRow>();var changes=new Dictionary<Guid,ForgeTransform2D>();
        foreach(var entity in targets)
        {
            var before=entity.Before;
            string? blocked=entity.Blocked;
            ForgeTransform2D? after=null;
            if(blocked is null)
            {
                double Delta(double old,double max,int axis)=>max==0?old:old+max*Unit(entity.Id,request.Seed,axis);
                double factor=1+request.ScalePercent/100*Unit(entity.Id,request.Seed,3);
                var pose=before with{PositionX=Delta(before.PositionX,request.X,0),PositionY=Delta(before.PositionY,request.Y,1),
                    RotationDegrees=Delta(before.RotationDegrees,request.Angle,2),ScaleX=before.ScaleX*factor,ScaleY=before.ScaleY*factor};
                if(!InspectorTransformRules.IsValid(pose))blocked="GroupVariationBounds";
                else {after=pose;if(pose!=before)changes.Add(entity.Id,pose);}
            }
            rows.Add(new(entity.Id,entity.Name,before,after,blocked));
        }
        return new(rows.ToArray(),changes);
    }
}
