using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private Func<Guid,bool>? _appearanceTrialAllowed;

    /// <summary>Visual trial availability requires live eligibility and exact editor ownership at this paused F5 boundary.</summary>
    private bool CanTrialAppearance(Guid id)=>_paused&&!_gameMode&&!IsNativeRendererVisible&&
        _appearanceTrialAllowed?.Invoke(id)==true&&_runtimeService.CanEditPreviewTrialAppearance(id);

    /// <summary>Capture one exact presentation; explicit confirmation changes only the live visual record.</summary>
    private async void OpenTrialAppearance(RuntimeEntitySnapshot target)
    {
        if(!CanTrialAppearance(target.Id)||!_runtimeService.TryReadPreviewTrialAppearance(target.Id,out var prior))return;
        try
        {
            var desired=await new RuntimeAppearanceTrialWindow(target.Name,prior??SceneSpritePresentation.Default,target.HasMaterial)
                .ShowDialog<SceneSpritePresentation?>(this);
            if(desired is null)return;
            ReportTrialAppearance(CanTrialAppearance(target.Id)&&_runtimeService.TryApplyPreviewTrialAppearance(target.Id,prior,desired.Value));
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            _appearanceComparison.Content=EditorLocalization.Get("RuntimeAppearanceTrialRejected");ToolTip.SetTip(_appearanceComparison,error.Message);
        }
    }

    /// <summary>Undo/redo only the latest visual trial, verifying current author locks and live eligibility again.</summary>
    private bool CanMoveTrialAppearance(bool redo)=>_runtimeService.PreviewTrialAppearanceHistoryTarget(redo) is Guid id&&CanTrialAppearance(id);
    private void MoveTrialAppearance(bool redo)=>ReportTrialAppearance(CanMoveTrialAppearance(redo)&&_runtimeService.TryMovePreviewTrialAppearance(redo));

    /// <summary>Render the exact visual state again without a simulation step; authoring transfer remains a separate command.</summary>
    private void ReportTrialAppearance(bool applied)
    {
        if(applied)Render(_runtimeService.CaptureSnapshot());
        string message=EditorLocalization.Get(applied?"RuntimeAppearanceTrialApplied":"RuntimeAppearanceTrialRejected");
        _appearanceComparison.Content=message;ToolTip.SetTip(_appearanceComparison,message);
    }
}
