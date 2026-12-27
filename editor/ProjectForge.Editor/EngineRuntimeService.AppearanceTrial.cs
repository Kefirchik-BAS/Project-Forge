namespace ProjectForge.Editor;

/// <summary>Paused visual-only trial history; no native transform, authored scene, or material library mutation.</summary>
internal sealed partial class EngineRuntimeService
{
    private sealed record TrialAppearanceChange(Guid Id,SceneSpritePresentation? Before,SceneSpritePresentation? After);
    private readonly List<TrialAppearanceChange> _trialAppearancePast=[];
    private readonly Stack<TrialAppearanceChange> _trialAppearanceFuture=[];
    private const int TrialAppearanceLimit=32;

    /// <summary>Only actual 2D visuals in the current paused world, not internal tile bodies, light-only or consumed entities.</summary>
    internal bool CanEditPreviewTrialAppearance(Guid id)=>!_disposed&&_behaviourPaused&&!GameEnded&&PendingScene is null&&
        !_particleOnlyEntities.Contains(id)&&!_lightOnlyEntities.Contains(id)&&!_hiddenVisuals.Contains(id)&&
        !IsConsumedPickup(id)&&_entityHandles.Any(e=>e.Key==id);

    /// <summary>Keep the exact optional presentation, including absence, so undo restores the same runtime snapshot.</summary>
    internal bool TryReadPreviewTrialAppearance(Guid id,out SceneSpritePresentation? appearance)
    {
        appearance=null;
        if(!CanEditPreviewTrialAppearance(id))return false;
        if(_presentations.TryGetValue(id,out var value))appearance=value;
        return appearance?.IsValid!=false;
    }

    /// <summary>Verify the precise prior value; only opacity, RGB and mirror bits may change in a trial.</summary>
    private bool TryWriteTrialAppearance(Guid id,SceneSpritePresentation? expected,SceneSpritePresentation? desired)
    {
        if(desired?.IsValid==false||!TryReadPreviewTrialAppearance(id,out var before)||before!=expected)return false;
        var source=before??SceneSpritePresentation.Default;var target=desired??SceneSpritePresentation.Default;
        if(target with{OpacityPercent=source.OpacityPercent,TintRgb=source.TintRgb,MirrorFlags=source.MirrorFlags}!=source)return false;
        if(desired is {} next)_presentations[id]=next;else _presentations.Remove(id);
        return true;
    }

    /// <summary>Record one visual trial; a value-equal input does not add history or change optional component presence.</summary>
    internal bool TryApplyPreviewTrialAppearance(Guid id,SceneSpritePresentation? expected,SceneSpritePresentation desired)
    {
        if(!TryReadPreviewTrialAppearance(id,out var prior)||prior!=expected||!desired.IsValid)return false;
        if((prior??SceneSpritePresentation.Default)==desired)return true;
        if(!TryWriteTrialAppearance(id,expected,desired))return false;
        if(_trialAppearancePast.Count==TrialAppearanceLimit)_trialAppearancePast.RemoveAt(0);
        _trialAppearancePast.Add(new(id,expected,desired));_trialAppearanceFuture.Clear();return true;
    }

    /// <summary>Only the most recent eligible object may be undone/redone in the current pause boundary.</summary>
    internal Guid? PreviewTrialAppearanceHistoryTarget(bool redo)
    {
        if(!_behaviourPaused)return null;
        var change=redo?_trialAppearanceFuture.TryPeek(out var next)?next:null:_trialAppearancePast.LastOrDefault();
        return change is not null&&CanEditPreviewTrialAppearance(change.Id)?change.Id:null;
    }

    /// <summary>Restore exact old optional presentation without modifying any other live component.</summary>
    internal bool TryMovePreviewTrialAppearance(bool redo)
    {
        if(PreviewTrialAppearanceHistoryTarget(redo) is not Guid)return false;
        var change=redo?_trialAppearanceFuture.Peek():_trialAppearancePast[^1];
        if(!TryWriteTrialAppearance(change.Id,redo?change.Before:change.After,redo?change.After:change.Before))return false;
        if(redo){_trialAppearanceFuture.Pop();_trialAppearancePast.Add(change);}
        else{_trialAppearancePast.RemoveAt(_trialAppearancePast.Count-1);_trialAppearanceFuture.Push(change);}
        return true;
    }

    /// <summary>No visual history crosses a tick or resume; graph state may have changed.</summary>
    private void ClearPreviewTrialAppearanceHistory(){_trialAppearancePast.Clear();_trialAppearanceFuture.Clear();}
}
