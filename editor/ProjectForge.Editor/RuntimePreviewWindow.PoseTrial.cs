using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Both editor ownership and the actual paused native world must permit a trial.</summary>
    private bool CanTrialPose(Guid id)=>_paused&&!_gameMode&&!IsNativeRendererVisible&&
        _poseTrialAllowed?.Invoke(id)==true&&_runtimeService.CanEditPreviewTrialPose(id);

    /// <summary>Open a validated, temporary transform draft for the picked object. No pose is written on cancel.</summary>
    private async void OpenTrialPose(RuntimeEntitySnapshot target)
    {
        if(!CanTrialPose(target.Id)||!_runtimeService.TryReadPreviewTrialPose(target.Id,out var prior))return;
        try
        {
            var draft=await new GroupTransformWindow([new(target.Id,target.Name,prior)],trial:true)
                .ShowDialog<Dictionary<Guid,ForgeTransform2D>?>(this);
            if(draft is null||!draft.TryGetValue(target.Id,out var desired))return;
            bool applied=CanTrialPose(target.Id)&&_runtimeService.TryApplyPreviewTrialPose(target.Id,prior,desired);
            ReportTrialPose(applied);
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            ToolTip.SetTip(_poseComparison,error.Message);
            _poseComparison.Content=EditorLocalization.Get("RuntimePoseTrialRejected");
        }
    }

    /// <summary>Only the live trial history is affected; the user may separately transfer a pose to authoring.</summary>
    private bool CanMoveTrialPose(bool redo)=>_runtimeService.PreviewTrialPoseHistoryTarget(redo) is Guid id&&CanTrialPose(id);

    /// <summary>Undo or redo the exact latest paused trial, with the same editor ownership guard.</summary>
    private void MoveTrialPose(bool redo)=>ReportTrialPose(CanMoveTrialPose(redo)&&_runtimeService.TryMovePreviewTrialPose(redo));

    /// <summary>Refresh the view from native ECS after a trial without stepping simulation.</summary>
    private void ReportTrialPose(bool applied)
    {
        if(applied)Render(_runtimeService.CaptureSnapshot());
        string message=EditorLocalization.Get(applied?"RuntimePoseTrialApplied":"RuntimePoseTrialRejected");
        _poseComparison.Content=message;ToolTip.SetTip(_poseComparison,message);
    }
}
