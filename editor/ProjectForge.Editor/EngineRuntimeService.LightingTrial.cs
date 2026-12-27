namespace ProjectForge.Editor;

/// <summary>Null target denotes ambient; a light target preserves exact live visibility and bounded source parameters.</summary>
internal readonly record struct RuntimeLightingTrialTarget(Guid? Light);
internal readonly record struct RuntimeLightingTrialState(int? Ambient,RuntimeLightValue? Light);
internal sealed record RuntimeLightingTrialEdit(RuntimeLightingTrialTarget Target,RuntimeLightingTrialState Before,RuntimeLightingTrialState After);

internal sealed partial class EngineRuntimeService
{
    private readonly List<RuntimeLightingTrialEdit> _trialLightingPast=[];
    private readonly Stack<RuntimeLightingTrialEdit> _trialLightingFuture=[];
    private const int TrialLightingLimit=32;

    /// <summary>Only a valid paused session and existing authored light catalog entry can be edited; ambient is separate.</summary>
    internal bool TryReadPreviewTrialLighting(RuntimeLightingTrialTarget target,out RuntimeLightingTrialState state)
    {
        state=default;
        if(_disposed||!_behaviourPaused||GameEnded||PendingScene is not null)return false;
        if(target.Light is not Guid id){state=new(AmbientLight,null);return AmbientLight is >=0 and <=100;}
        if(!_pointLights.TryGetValue(id,out var settings)||!settings.IsValid||IsConsumedPickup(id)||
            !_entityHandles.Any(e=>e.Key==id))return false;
        state=new(null,new RuntimeLightValue(settings,!_hiddenVisuals.Contains(id)));return true;
    }

    /// <summary>Validate exact live state and bounded shape before writing just ambient or one point-light setting.</summary>
    private bool TryWriteTrialLighting(RuntimeLightingTrialTarget target,RuntimeLightingTrialState expected,RuntimeLightingTrialState desired)
    {
        if(!TryReadPreviewTrialLighting(target,out var prior)||prior!=expected)return false;
        if(target.Light is Guid id)
        {
            if(desired.Ambient.HasValue||desired.Light is not {} light||!light.Settings.IsValid||
                prior.Light is not {} before||before.Visible!=light.Visible)return false;
            _pointLights[id]=light.Settings;
        }
        else
        {
            if(desired.Light.HasValue||desired.Ambient is not int ambient||ambient is <0 or >100)return false;
            AmbientLight=ambient;
        }
        return true;
    }

    /// <summary>One live lighting edit, no simulation step or authoring operation; no-op does not add history.</summary>
    internal bool TryApplyPreviewTrialLighting(RuntimeLightingTrialEdit edit)
    {
        if(!TryWriteTrialLighting(edit.Target,edit.Before,edit.After))return false;
        if(edit.Before==edit.After)return true;
        if(_trialLightingPast.Count==TrialLightingLimit)_trialLightingPast.RemoveAt(0);
        _trialLightingPast.Add(edit);_trialLightingFuture.Clear();return true;
    }

    /// <summary>Retrieve the latest valid target; the nullable wrapper distinguishes ambient from an empty history.</summary>
    internal RuntimeLightingTrialTarget? PreviewTrialLightingHistoryTarget(bool redo)
    {
        if(!_behaviourPaused)return null;
        var edit=redo?_trialLightingFuture.TryPeek(out var next)?next:null:_trialLightingPast.LastOrDefault();
        return edit is not null&&TryReadPreviewTrialLighting(edit.Target,out _)?edit.Target:null;
    }

    /// <summary>Undo or redo the exact captured ambient/source state, preserving pose and visibility.</summary>
    internal bool TryMovePreviewTrialLighting(bool redo)
    {
        if(PreviewTrialLightingHistoryTarget(redo) is not {} target)return false;
        var edit=redo?_trialLightingFuture.Peek():_trialLightingPast[^1];
        if(!TryWriteTrialLighting(target,redo?edit.Before:edit.After,redo?edit.After:edit.Before))return false;
        if(redo){_trialLightingFuture.Pop();_trialLightingPast.Add(edit);}
        else{_trialLightingPast.RemoveAt(_trialLightingPast.Count-1);_trialLightingFuture.Push(edit);}
        return true;
    }

    /// <summary>Graph ticks or resume invalidate the trial history, not the current visual state itself.</summary>
    private void ClearPreviewTrialLightingHistory(){_trialLightingPast.Clear();_trialLightingFuture.Clear();}
}
