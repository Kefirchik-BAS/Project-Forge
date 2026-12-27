using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _lightingComparison=new(){Name="RuntimeLightingComparison",IsVisible=false,IsEnabled=false,
        Margin=new Thickness(3),Padding=new Thickness(10,5)};
    private RuntimeLightingBaseline? _lightingBaseline;
    private Func<RuntimeLightingTransfer,RuntimePoseTransferResult>? _lightingTransfer;

    /// <summary>Only configured editor F5 previews show this light diagnostic, enabled on pause.</summary>
    private void RefreshLightingComparison()
    {
        _lightingComparison.Content=EditorLocalization.Get("RuntimeLightingTitle");
        _lightingComparison.IsVisible=_lightingBaseline is not null&&!_gameMode;
        _lightingComparison.IsEnabled=_lightingBaseline is not null&&_paused&&!_gameMode;
        ToolTip.SetTip(_lightingComparison,EditorLocalization.Get("RuntimeLightingHint"));
    }

    /// <summary>Compare one immutable snapshot; only an explicit accepted request reaches the scene owner.</summary>
    private async void OpenLightingComparison(Guid? preferred=null)
    {
        if(!_paused||_gameMode||_lightingBaseline is not {} baseline)return;
        try
        {
            var snapshot=_runtimeService.CaptureLightingComparison();
            var request=await new RuntimeLightingComparisonWindow(_poseScene,baseline,snapshot,_lightingTransfer is not null,preferred)
                .ShowDialog<RuntimeLightingTransfer?>(this);
            if(request is not null&&_lightingTransfer is {} apply)
            {
                string key=apply(request) switch
                {
                    RuntimePoseTransferResult.Applied=>"RuntimeLightingTransferApplied",
                    RuntimePoseTransferResult.Unchanged=>"RuntimeLightingTransferUnchanged",
                    _=>"RuntimeLightingTransferRejected"
                };
                _lightingComparison.Content=EditorLocalization.Get(key);ToolTip.SetTip(_lightingComparison,EditorLocalization.Get(key));
            }
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            _lightingComparison.Content=EditorLocalization.Get("RuntimeLightingFailure");ToolTip.SetTip(_lightingComparison,error.Message);
        }
    }
}
