using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _appearanceComparison=new(){Name="RuntimeAppearanceComparison",IsVisible=false,IsEnabled=false,
        Margin=new Thickness(3),Padding=new Thickness(10,5)};
    private RuntimeAppearanceBaseline[]? _appearanceBaseline;
    private Func<RuntimeAppearanceTransfer[],RuntimePoseTransferResult>? _appearanceTransfer;

    /// <summary>Refresh the editor-only diagnostic alongside the pose inspector without sampling live data.</summary>
    private void RefreshAppearanceComparison()
    {
        _appearanceComparison.Content=EditorLocalization.Get("RuntimeAppearanceTitle");
        _appearanceComparison.IsVisible=_appearanceBaseline is not null&&!_gameMode;
        _appearanceComparison.IsEnabled=_appearanceBaseline is not null&&_paused&&!_gameMode;
        ToolTip.SetTip(_appearanceComparison,EditorLocalization.Get("RuntimeAppearanceHint"));
    }

    /// <summary>Acquire one immutable paused snapshot, and optionally transfer marked fields to the authored scene, never mutating runtime or material library.</summary>
    private async void OpenAppearanceComparison(Guid? preferredId=null)
    {
        if(!_paused||_gameMode||_appearanceBaseline is not {} baseline)return;
        try
        {
            var rows=RuntimeAppearanceComparison.Compare(baseline,_runtimeService.CaptureSnapshot());
            var request=await new RuntimeAppearanceComparisonWindow(_poseScene,rows,preferredId,_appearanceTransfer is not null)
                .ShowDialog<RuntimeAppearanceTransfer[]?>(this);
            if(request is not null&&_appearanceTransfer is {} apply)
            {
                string key=apply(request) switch
                {
                    RuntimePoseTransferResult.Applied=>"RuntimeAppearanceTransferApplied",
                    RuntimePoseTransferResult.Unchanged=>"RuntimeAppearanceTransferUnchanged",
                    _=>"RuntimeAppearanceTransferRejected"
                };
                _appearanceComparison.Content=EditorLocalization.Get(key);
                ToolTip.SetTip(_appearanceComparison,EditorLocalization.Get(key));
            }
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            _appearanceComparison.Content=EditorLocalization.Get("RuntimeAppearanceFailure");
            ToolTip.SetTip(_appearanceComparison,error.Message);
        }
    }
}
