namespace ProjectForge.Editor;

/// <summary>One authored object captured once at preview start, independently of later editor changes.</summary>
internal sealed record RuntimePoseBaseline(Guid Id,string Name,bool Enabled,ForgeTransform2D Pose);

internal enum RuntimePoseStatus { Changed, Unchanged, Disabled, Missing, OutOfBounds }

/// <summary>Immutable comparison against one native snapshot; no runtime or scene writes.</summary>
internal sealed record RuntimePoseRow(RuntimePoseBaseline Source,ForgeTransform2D? Live,RuntimePoseStatus Status);

/// <summary>Pure comparison of scene-start poses and live UUID-matched 2D transforms.</summary>
internal static class RuntimePoseComparison
{
    /// <summary>Copy authored pose values before simulation starts, retaining disabled objects for diagnostics.</summary>
    internal static RuntimePoseBaseline[] Baseline(IEnumerable<ForgeSceneEntity> entities)=>
        entities.Select(e=>new RuntimePoseBaseline(e.Id,e.Name,e.Enabled,ForgeSceneTransform2D.Read(e))).ToArray();

    /// <summary>Native transforms use Float32; equality at that precision avoids false edits from ordinary conversion.</summary>
    internal static bool SameNative(double authored,double live)=>float.IsFinite((float)authored)&&float.IsFinite((float)live)&&(float)authored==(float)live;

    /// <summary>Compare all five fields, including rotation and independently scaled axes.</summary>
    internal static bool SameNative(ForgeTransform2D authored,ForgeTransform2D live)=>
        SameNative(authored.PositionX,live.PositionX)&&SameNative(authored.PositionY,live.PositionY)&&
        SameNative(authored.RotationDegrees,live.RotationDegrees)&&SameNative(authored.ScaleX,live.ScaleX)&&SameNative(authored.ScaleY,live.ScaleY);

    /// <summary>Match by stable UUID only; disabled and consumed/missing entities remain explicit rows.</summary>
    internal static RuntimePoseRow[] Compare(IReadOnlyList<RuntimePoseBaseline> baseline,IReadOnlyList<RuntimeEntitySnapshot> live)
    {
        var poses=live.ToDictionary(e=>e.Id,e=>e.Transform);
        return baseline.Select(source=>
        {
            if(!source.Enabled)return new RuntimePoseRow(source,null,RuntimePoseStatus.Disabled);
            if(!poses.TryGetValue(source.Id,out var pose))return new RuntimePoseRow(source,null,RuntimePoseStatus.Missing);
            return new RuntimePoseRow(source,pose,!InspectorTransformRules.IsValid(pose)?RuntimePoseStatus.OutOfBounds:
                SameNative(source.Pose,pose)?RuntimePoseStatus.Unchanged:RuntimePoseStatus.Changed);
        }).ToArray();
    }
}
