using Avalonia;

namespace ProjectForge.Editor;

/// <summary>One authored, enabled non-trigger collider's outer oriented rectangle. Masks are explicitly conservative.</summary>
internal sealed record RoomColliderOutline(Guid EntityId,WorldBox Box,bool MaskEnvelope)
{
    internal Rect Bounds
    {
        get
        {
            double w=Math.Abs(Box.U.X)*Box.HalfX+Math.Abs(Box.V.X)*Box.HalfY;
            double h=Math.Abs(Box.U.Y)*Box.HalfX+Math.Abs(Box.V.Y)*Box.HalfY;
            return new Rect(Box.Center.X-w,Box.Center.Y-h,2*w,2*h);
        }
    }
}

/// <summary>Immutable geometric diagnostics. This is not a physics simulation or proof of blocked travel.</summary>
internal sealed record RoomCollisionReview(RoomColliderOutline[] Visible,HashSet<Guid> Colliders,HashSet<RoomWall> Walls,int MaskOverlaps);

internal sealed class RoomCollisionPreview
{
    private readonly RoomColliderOutline[] _outlines;

    /// <summary>Use the shared authored world-space collider transform, but never expand a mask into potentially millions of pieces.</summary>
    internal RoomCollisionPreview(ForgeSceneEntity[] entities)
    {
        var outlines=new List<RoomColliderOutline>();
        foreach(var entity in entities)
        {
            if(!entity.Enabled||SceneBox2D.Read(entity) is not {} box||box.IsTrigger)continue;
            var pose=ForgeSceneTransform2D.Read(entity);
            if(!InspectorTransformRules.IsValid(pose))continue;
            var envelope=(box with{Mask=null}).Parts(pose)[0];
            outlines.Add(new(entity.Id,envelope,box.Mask is not null));
        }
        _outlines=outlines.ToArray();
    }

    /// <summary>Use shared positive-area SAT tests and bounded spatial indices. Touching edges are not overlap.</summary>
    internal RoomCollisionReview Inspect(RoomLayoutReview review)
    {
        var colliders=new HashSet<Guid>();var walls=new HashSet<RoomWall>();int masked=0;
        var r=review.Request;
        var extent=new Rect(r.X-r.InteriorWidth/2-r.Thickness,r.Y-r.InteriorHeight/2-r.Thickness,
            r.InteriorWidth+2*r.Thickness,r.InteriorHeight+2*r.Thickness);
        var visible=_outlines.Where(outline=>
        {
            var b=outline.Bounds;
            return b.Right>=extent.Left&&b.Left<=extent.Right&&b.Bottom>=extent.Top&&b.Top<=extent.Bottom;
        }).ToArray();
        if(!review.CanApply||visible.Length==0)return new(visible,colliders,walls,0);
        static WorldBox Wall(RoomWall wall)=>new(new Vector(wall.Bounds.Center.X,wall.Bounds.Center.Y),
            new Vector(1,0),new Vector(0,1),wall.Bounds.Width/2,wall.Bounds.Height/2);
        var wallIndex=new CollisionIndex(review.Walls.Select(Wall).ToArray());
        var colliderIndex=new CollisionIndex(visible.Select(x=>x.Box).ToArray());
        foreach(var item in visible)
            if(wallIndex.HasOverlap(item.Box,default)){colliders.Add(item.EntityId);if(item.MaskEnvelope)masked++;}
        foreach(var wall in review.Walls)
            if(colliderIndex.HasOverlap(Wall(wall),default))walls.Add(wall);
        return new(visible,colliders,walls,masked);
    }
}
