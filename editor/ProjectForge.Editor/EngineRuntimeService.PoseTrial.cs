namespace ProjectForge.Editor;

/// <summary>Paused, session-only editor trial history; never advances the world or edits scene files.</summary>
internal sealed partial class EngineRuntimeService
{
    private sealed record TrialPoseChange(Guid Id,ForgeTransform2D Before,ForgeTransform2D After);
    private readonly List<TrialPoseChange> _trialPosePast=[];
    private readonly Stack<TrialPoseChange> _trialPoseFuture=[];
    private const int TrialPoseLimit=32;

    /// <summary>Only free, visible 2D decoration transforms may be tested. Physics, input and managed behaviours retain ownership.</summary>
    internal bool CanEditPreviewTrialPose(Guid id)=>!_disposed&&_behaviourPaused&&!GameEnded&&PendingScene is null&&
        _graphTransformTargets.Contains(id)&&id!=_controlledId&&!_boxes.ContainsKey(id)&&
        !_hiddenVisuals.Contains(id)&&!IsConsumedPickup(id)&&!_particleOnlyEntities.Contains(id)&&!_lightOnlyEntities.Contains(id)&&
        _presentations.GetValueOrDefault(id,SceneSpritePresentation.Default).OpacityPercent>0&&
        !InspectBehaviours().Any(binding=>binding.Entity.Value==id)&&TryFindGraphBody(id,out _);

    /// <summary>Get a finite current native pose from the eligible entity in this paused world.</summary>
    internal bool TryReadPreviewTrialPose(Guid id,out ForgeTransform2D pose)
    {
        pose=default;
        if(!CanEditPreviewTrialPose(id)||!TryFindGraphBody(id,out ulong handle))return false;
        var native=new ForgeAbiTransform2D{StructSize=Transform2DSize};
        if(ForgeNative.GetEntityTransform2D(_engine,_world,handle,ref native)!=0)return false;
        pose=new(native.PositionX,native.PositionY,native.RotationDegrees,native.ScaleX,native.ScaleY);
        return ValidTrialPose(pose);
    }

    /// <summary>Check the editor bounds and the representable native Float32 range before any write.</summary>
    internal static bool ValidTrialPose(ForgeTransform2D pose)=>InspectorTransformRules.IsValid(pose)&&
        float.IsFinite((float)pose.RotationDegrees)&&(float)pose.ScaleX>0&&(float)pose.ScaleY>0;

    /// <summary>Write a single live pose only if the captured starting value is still exact and eligible.</summary>
    private bool TryWriteTrialPose(Guid id,ForgeTransform2D expected,ForgeTransform2D desired,out ForgeTransform2D actual)
    {
        actual=default;
        if(!ValidTrialPose(desired)||!TryReadPreviewTrialPose(id,out var prior)||prior!=expected||
            !TryFindGraphBody(id,out ulong handle))return false;
        if(RuntimePoseComparison.SameNative(prior,desired)){actual=prior;return true;}
        var native=new ForgeAbiTransform2D{StructSize=Transform2DSize,PositionX=desired.PositionX,PositionY=desired.PositionY,
            RotationDegrees=desired.RotationDegrees,ScaleX=desired.ScaleX,ScaleY=desired.ScaleY};
        if(ForgeNative.SetEntityTransform2D(_engine,_world,handle,ref native)!=0)return false;
        // The entity and its transform remain alive at the same paused world boundary.
        return TryReadPreviewTrialPose(id,out actual);
    }

    /// <summary>Record one successful independent trial without mutating editor document history.</summary>
    internal bool TryApplyPreviewTrialPose(Guid id,ForgeTransform2D expected,ForgeTransform2D desired)
    {
        if(!TryWriteTrialPose(id,expected,desired,out var actual))return false;
        if(actual==expected)return true;
        if(_trialPosePast.Count==TrialPoseLimit)_trialPosePast.RemoveAt(0);
        _trialPosePast.Add(new(id,expected,actual));_trialPoseFuture.Clear();
        return true;
    }

    /// <summary>The next undo/redo can only target the most recent eligible object at this boundary.</summary>
    internal Guid? PreviewTrialPoseHistoryTarget(bool redo)
    {
        if(!_behaviourPaused)return null;
        var change=redo?_trialPoseFuture.TryPeek(out var next)?next:null:_trialPosePast.LastOrDefault();
        return change is not null&&CanEditPreviewTrialPose(change.Id)?change.Id:null;
    }

    /// <summary>Undo or redo a trial only when the exact expected live pose still matches.</summary>
    internal bool TryMovePreviewTrialPose(bool redo)
    {
        if(PreviewTrialPoseHistoryTarget(redo) is not Guid)return false;
        var change=redo?_trialPoseFuture.Peek():_trialPosePast[^1];
        var expected=redo?change.Before:change.After;
        var desired=redo?change.After:change.Before;
        if(!TryWriteTrialPose(change.Id,expected,desired,out var actual)||actual!=desired)return false;
        if(redo){_trialPoseFuture.Pop();_trialPosePast.Add(change);}
        else{_trialPosePast.RemoveAt(_trialPosePast.Count-1);_trialPoseFuture.Push(change);}
        return true;
    }

    /// <summary>Do not allow a pose-only undo across a simulation tick or resume.</summary>
    private void ClearPreviewTrialPoseHistory(){_trialPosePast.Clear();_trialPoseFuture.Clear();}
}
