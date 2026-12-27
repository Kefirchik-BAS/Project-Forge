namespace ProjectForge.Editor;

/// <summary>Explicit field selection from one immutable paused comparison row.</summary>
[Flags]
internal enum RuntimePoseFields
{
    None=0,PositionX=1,PositionY=2,Rotation=4,ScaleX=8,ScaleY=16,All=31
}

internal sealed record RuntimePoseTransfer(Guid Id,ForgeTransform2D Authored,ForgeTransform2D Live,RuntimePoseFields Fields);
internal enum RuntimePoseTransferResult { Applied,Unchanged,Rejected }

/// <summary>Plan individual fields without replacing unrelated exact authored values or changing the native world.</summary>
internal static class RuntimePoseTransferPlan
{
    internal const int BatchLimit=64;
    /// <summary>Map the five inspector fields to stable selection bits.</summary>
    internal static RuntimePoseFields Bit(InspectorTransformRules.Field field)=>(RuntimePoseFields)(1<<(int)field);

    /// <summary>Reject stale selected fields, invalid poses, unknown flags or unchanged requested fields atomically.</summary>
    internal static bool TryPlan(ForgeTransform2D current,RuntimePoseTransfer transfer,out ForgeTransform2D result)
    {
        result=current;
        if(transfer.Fields==RuntimePoseFields.None||(transfer.Fields&~RuntimePoseFields.All)!=0||
            !InspectorTransformRules.IsValid(current)||!InspectorTransformRules.IsValid(transfer.Authored)||!InspectorTransformRules.IsValid(transfer.Live))return false;
        var candidate=current;
        foreach(var field in Enum.GetValues<InspectorTransformRules.Field>())
        {
            if((transfer.Fields&Bit(field))==0)continue;
            double expected=InspectorTransformRules.Read(transfer.Authored,field),target=InspectorTransformRules.Read(transfer.Live,field);
            double actual=InspectorTransformRules.Read(current,field);
            if(RuntimePoseComparison.SameNative(expected,target)||actual!=expected&&actual!=target)return false;
            candidate=InspectorTransformRules.With(candidate,field,target);
        }
        if(!InspectorTransformRules.IsValid(candidate))return false;
        result=candidate;return true;
    }
}
