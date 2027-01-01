namespace ProjectForge.ManagedRuntime;

/// <summary>A bounded, integer world-space offset from an encounter NPC's authored origin.
/// The origin is implicit and must not itself be repeated as a waypoint.</summary>
public readonly record struct EncounterPatrolPoint(int X,int Y)
{
    /// <summary>Maximum authored waypoints, not counting the implicit origin.</summary>
    public const int MaximumPoints=8;
    /// <summary>Maximum radial distance from the origin in world units.</summary>
    public const int MaximumRadius=500;

    /// <summary>Reject adjacent duplicates, explicit origin and out-of-range points before materializing movement.</summary>
    public static bool IsValidRoute(IReadOnlyList<EncounterPatrolPoint>? points)
    {
        if(points is null||points.Count is <1 or >MaximumPoints)return false;
        for(int i=0;i<points.Count;i++)
        {
            var p=points[i];
            if(p.X is <-MaximumRadius or >MaximumRadius||p.Y is <-MaximumRadius or >MaximumRadius||
                (p.X==0&&p.Y==0)||p.X*p.X+p.Y*p.Y>MaximumRadius*MaximumRadius||
                i>0&&p==points[i-1])return false;
        }
        return true;
    }
}
