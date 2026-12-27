using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _poseComparison=new(){Name="RuntimePoseComparison",IsVisible=false,IsEnabled=false,Margin=new Thickness(3),Padding=new Thickness(10,5)};
    private RuntimePoseBaseline[]? _poseBaseline;
    private string _poseScene="";
    private Func<RuntimePoseTransfer[],RuntimePoseTransferResult>? _poseTransfer;
    private Func<Guid,bool>? _poseTrialAllowed;

    /// <summary>Register the exact starting scene for editor F5 only, never for standalone or hardware checks.</summary>
    internal void EnablePoseComparison(ForgeSceneManifest scene,Func<RuntimePoseTransfer[],RuntimePoseTransferResult>? transfer=null,Func<Guid,bool>? trialAllowed=null,Func<RuntimeAppearanceTransfer[],RuntimePoseTransferResult>? appearanceTransfer=null,Func<Guid,bool>? appearanceTrialAllowed=null,Func<RuntimeLightingTransfer,RuntimePoseTransferResult>? lightingTransfer=null,Func<RuntimeLightingTrialTarget,bool>? lightingTrialAllowed=null)
    {
        _poseBaseline=RuntimePoseComparison.Baseline(scene.Entities);
        _appearanceBaseline=RuntimeAppearanceComparison.Baseline(scene.Entities);
        _appearanceTransfer=appearanceTransfer;
        _appearanceTrialAllowed=appearanceTrialAllowed;
        _lightingBaseline=RuntimeLightingComparison.Baseline(scene);_lightingTransfer=lightingTransfer;_lightingTrialAllowed=lightingTrialAllowed;_poseTransfer=transfer;_poseTrialAllowed=trialAllowed;
        _poseScene=scene.Name;_poseComparison.IsVisible=true;EnableFrameProfiler();EnableTriggerTimeline(scene);RefreshPoseComparison();
    }

    /// <summary>Keep the action available only at a stopped simulation boundary.</summary>
    private void RefreshPoseComparison()
    {
        _poseComparison.Content=EditorLocalization.Get("RuntimePoseTitle");
        _poseComparison.IsEnabled=_poseBaseline is not null&&_paused&&!_gameMode;
        ToolTip.SetTip(_poseComparison,EditorLocalization.Get("RuntimePoseHint"));
        RefreshTrialDragMode();
        RefreshAppearanceComparison();
        RefreshLightingComparison();
        RefreshLightingTrial();
    }

    /// <summary>Open a single snapshot only while paused; no continuous sampling; only a returned explicit request can edit authoring.</summary>
    private async void OpenPoseComparison(Guid? preferredId=null)
    {
        if(!_paused||_gameMode||_poseBaseline is not {} baseline)return;
        try
        {
            var comparison=RuntimePoseComparison.Compare(baseline,_runtimeService.CaptureSnapshot());
            var request=await new RuntimePoseComparisonWindow(_poseScene,comparison,_poseTransfer is not null,preferredId).ShowDialog<RuntimePoseTransfer[]?>(this);
            if(request is not null&&_poseTransfer is {} apply)
            {
                var result=apply(request);
                string key=result switch
                {
                    RuntimePoseTransferResult.Applied=>"RuntimePoseTransferApplied",
                    RuntimePoseTransferResult.Unchanged=>"RuntimePoseTransferUnchanged",
                    _=>"RuntimePoseTransferRejected"
                };
                _poseComparison.Content=EditorLocalization.Get(key);
                ToolTip.SetTip(_poseComparison,EditorLocalization.Get(key));
            }
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            _poseComparison.Content=EditorLocalization.Get("RuntimePoseFailure");
            ToolTip.SetTip(_poseComparison,error.Message);
        }
    }
}
