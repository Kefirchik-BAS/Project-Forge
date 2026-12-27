using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _lightingTrial=new(){Name="RuntimeLightingTrial",IsVisible=false,IsEnabled=false,
        Margin=new Thickness(3),Padding=new Thickness(10,5)};
    private Func<RuntimeLightingTrialTarget,bool>? _lightingTrialAllowed;

    /// <summary>Only configured software F5 previews offer explicit paused light trials.</summary>
    private void RefreshLightingTrial()
    {
        _lightingTrial.Content=EditorLocalization.Get("RuntimeLightingTrialTitle");
        _lightingTrial.IsVisible=_lightingTrialAllowed is not null&&!_gameMode&&!IsNativeRendererVisible;
        _lightingTrial.IsEnabled=_lightingTrial.IsVisible&&_paused;
        ToolTip.SetTip(_lightingTrial,EditorLocalization.Get("RuntimeLightingTrialHelp"));
    }

    /// <summary>Verify the current editor session and exact live target before presenting or applying a trial.</summary>
    private bool CanTrialLighting(RuntimeLightingTrialTarget target)=>_paused&&!_gameMode&&!IsNativeRendererVisible&&
        _lightingTrialAllowed?.Invoke(target)==true&&_runtimeService.TryReadPreviewTrialLighting(target,out _);

    /// <summary>Build a bounded immutable list of editable ambient/source states, including hidden lights, and apply only the returned explicit single draft.</summary>
    private async void OpenTrialLighting(RuntimeLightingTrialTarget? preferred=null)
    {
        if(!_paused||_gameMode||IsNativeRendererVisible||_lightingBaseline is not {} baseline||_lightingTrialAllowed is null)return;
        try
        {
            var choices=new List<RuntimeLightingTrialWindow.Choice>();
            void Add(RuntimeLightingTrialTarget target,string name)
            {
                if(CanTrialLighting(target)&&_runtimeService.TryReadPreviewTrialLighting(target,out var state))choices.Add(new(target,name,state));
            }
            Add(new(null),EditorLocalization.Get("RuntimeLightingAmbient"));
            foreach(var source in baseline.Lights.Where(e=>e.Enabled).OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Id))
                Add(new(source.Id),source.Name);
            if(choices.Count==0)return;
            var draft=await new RuntimeLightingTrialWindow(choices,preferred).ShowDialog<RuntimeLightingTrialEdit?>(this);
            if(draft is not null)ReportTrialLighting(CanTrialLighting(draft.Target)&&_runtimeService.TryApplyPreviewTrialLighting(draft));
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException)
        {
            _lightingTrial.Content=EditorLocalization.Get("RuntimeLightingTrialRejected");ToolTip.SetTip(_lightingTrial,error.Message);
        }
    }

    /// <summary>Ambient and source trials share one chronological temporary history; recheck source lock on undo/redo.</summary>
    private bool CanMoveTrialLighting(bool redo)=>_runtimeService.PreviewTrialLightingHistoryTarget(redo) is {} target&&CanTrialLighting(target);
    private void MoveTrialLighting(bool redo)=>ReportTrialLighting(CanMoveTrialLighting(redo)&&_runtimeService.TryMovePreviewTrialLighting(redo));

    /// <summary>Refresh the light map immediately without stepping the world; scene transfer remains separate.</summary>
    private void ReportTrialLighting(bool applied)
    {
        if(applied)Render(_runtimeService.CaptureSnapshot());
        string message=EditorLocalization.Get(applied?"RuntimeLightingTrialApplied":"RuntimeLightingTrialRejected");
        _lightingComparison.Content=message;ToolTip.SetTip(_lightingComparison,message);
    }
}
