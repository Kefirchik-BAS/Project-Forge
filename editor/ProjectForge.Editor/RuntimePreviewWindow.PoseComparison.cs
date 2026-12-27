using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _poseComparison=new(){Name="RuntimePoseComparison",IsVisible=false,IsEnabled=false,Margin=new Thickness(3),Padding=new Thickness(10,5)};
    private RuntimePoseBaseline[]? _poseBaseline;
    private string _poseScene="";

    /// <summary>Register the exact starting scene for editor F5 only, never for standalone or hardware checks.</summary>
    internal void EnablePoseComparison(ForgeSceneManifest scene)
    {
        _poseBaseline=RuntimePoseComparison.Baseline(scene.Entities);
        _poseScene=scene.Name;_poseComparison.IsVisible=true;RefreshPoseComparison();
    }

    /// <summary>Keep the action available only at a stopped simulation boundary.</summary>
    private void RefreshPoseComparison()
    {
        _poseComparison.Content=EditorLocalization.Get("RuntimePoseTitle");
        _poseComparison.IsEnabled=_poseBaseline is not null&&_paused&&!_gameMode;
        ToolTip.SetTip(_poseComparison,EditorLocalization.Get("RuntimePoseHint"));
    }

    /// <summary>Open a single snapshot only while paused; no continuous sampling or authored edits.</summary>
    private async void OpenPoseComparison()
    {
        if(!_paused||_gameMode||_poseBaseline is not {} baseline)return;
        try
        {
            var comparison=RuntimePoseComparison.Compare(baseline,_runtimeService.CaptureSnapshot());
            await new RuntimePoseComparisonWindow(_poseScene,comparison).ShowDialog(this);
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            _poseComparison.Content=EditorLocalization.Get("RuntimePoseFailure");
            ToolTip.SetTip(_poseComparison,error.Message);
        }
    }
}
