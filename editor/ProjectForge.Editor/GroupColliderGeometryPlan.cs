namespace ProjectForge.Editor;

/// <summary>Optional local geometry fields. Relative dimensions use percentages; relative offsets use local-unit deltas.</summary>
internal sealed record GroupColliderGeometryRequest(bool RelativeSize,bool RelativeOffset,double? Width,double? Height,double? X,double? Y);

internal sealed record GroupColliderGeometryReview(GroupColliderCopyRow[] Rows,Dictionary<Guid,ForgeSceneEntity> Changes)
{
    internal int Skipped=>Rows.Count(row=>row.Blocked is not null);
}

/// <summary>Resize or shift existing local collider contours without changing masks, physics, trigger actions or entity transforms.</summary>
internal static class GroupColliderGeometryPlan
{
    internal static GroupColliderGeometryReview Review(ForgeSceneEntity[] selected,GroupColliderGeometryRequest request,IReadOnlySet<Guid> hidden)
    {
        if(selected.Length is <2 or >GroupColliderCopyPlan.Limit||selected.Select(e=>e.Id).Distinct().Count()!=selected.Length||
            new[]{request.Width,request.Height,request.X,request.Y}.Any(v=>v.HasValue&&!double.IsFinite(v.Value))||
            request.RelativeSize&&(request.Width is <1 or >1000||request.Height is <1 or >1000)||
            !request.RelativeSize&&(request.Width is <0.1 or >20000||request.Height is <0.1 or >20000)||
            request.X is <-10000 or >10000||request.Y is <-10000 or >10000)
            throw new InvalidDataException(EditorLocalization.Get("GroupGeometryInvalid"));
        var rows=new List<GroupColliderCopyRow>();var changes=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var entity in selected)
        {
            var before=SceneBox2D.Read(entity);
            string? blocked=hidden.Contains(entity.Id)?"GroupColliderProtected":entity.PrefabInstance is not null?"GroupColliderLinked":
                before is null?"GroupColliderCopyMissing":null;
            SceneBox2D? after=null;
            if(blocked is null&&before is {} box)
            {
                double Size(double current,double? value)=>value is double v?(request.RelativeSize?current*(v/100):v):current;
                double Offset(double current,double? value)=>value is double v?(request.RelativeOffset?current+v:v):current;
                var proposed=box with{Width=Size(box.Width,request.Width),Height=Size(box.Height,request.Height),
                    OffsetX=Offset(box.OffsetX,request.X),OffsetY=Offset(box.OffsetY,request.Y)};
                if(proposed.Width is <0.1 or >20000||proposed.Height is <0.1 or >20000||
                    proposed.OffsetX is <-10000 or >10000||proposed.OffsetY is <-10000 or >10000)
                    blocked="GroupGeometryRange";
                else if(proposed!=box)
                {
                    // Preserve authored component order and exact other properties. Use the canonical writer only
                    // for a legacy shape needing explicit offset fields; otherwise retain its current schema.
                    var component=entity.Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
                    ForgeSceneComponent replacement;
                    if(component.SchemaVersion==1&&(proposed.OffsetX!=0||proposed.OffsetY!=0))
                        replacement=SceneBox2D.Write(entity,proposed).Components.Single(c=>c.TypeId==SceneBox2D.TypeId);
                    else
                    {
                        var data=new Dictionary<string,object?>(component.Data){["width"]=proposed.Width,["height"]=proposed.Height};
                        if(component.SchemaVersion>=2){data["offset_x"]=proposed.OffsetX;data["offset_y"]=proposed.OffsetY;}
                        replacement=component with{Data=data};
                    }
                    var edited=entity with{Components=entity.Components.Select(c=>ReferenceEquals(c,component)?replacement:c).ToArray()};
                    if(SceneBox2D.Read(edited)!=proposed)throw new InvalidDataException(EditorLocalization.Get("GroupGeometryInvalid"));
                    changes.Add(entity.Id,edited);after=proposed;
                }
                else after=box;
            }
            rows.Add(new(entity.Id,entity.Name,before,after,blocked));
        }
        return new(rows.ToArray(),changes);
    }
}
