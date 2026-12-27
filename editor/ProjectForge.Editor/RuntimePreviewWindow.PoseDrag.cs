using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly ToggleButton _trialDragToggle=new(){Name="RuntimePoseTrialDrag",IsVisible=false,IsEnabled=false,
        Margin=new Thickness(3),Padding=new Thickness(10,5)};
    private sealed record TrialDrag(Guid Id,ForgeTransform2D Original,Point PointerStart,double Zoom,Border Marker,
        double Left,double Top,IPointer? Pointer);
    private TrialDrag? _trialDrag;
    private ForgeTransform2D _trialDragDesired;

    /// <summary>Make dragging an explicit paused-editor mode, absent from ordinary gameplay and GPU surfaces.</summary>
    private void RefreshTrialDragMode()
    {
        bool eligible=_paused&&!_gameMode&&_poseTrialAllowed is not null&&_nativeHost?.IsVisible!=true;
        _trialDragToggle.Content=EditorLocalization.Get("RuntimePoseTrialDrag");
        ToolTip.SetTip(_trialDragToggle,EditorLocalization.Get("RuntimePoseTrialDragHint"));
        _trialDragToggle.IsVisible=_poseTrialAllowed is not null&&!_gameMode&&_nativeHost?.IsVisible!=true;
        _trialDragToggle.IsEnabled=eligible;
        if(!eligible){_trialDragToggle.IsChecked=false;CancelTrialDrag();}
    }

    /// <summary>Capture the topmost editable rendered marker and an exact original native pose; no world write.</summary>
    internal bool TryBeginTrialDrag(Point point,IPointer? pointer=null)
    {
        if(_trialDrag is not null||_trialDragToggle.IsChecked!=true||!_trialDragToggle.IsEnabled||
            PickRenderedEntity(point) is not {} hit||!CanTrialPose(hit.Id)||
            !_runtimeService.TryReadPreviewTrialPose(hit.Id,out var prior)||prior!=hit.Transform||
            !double.IsFinite(_cameraZoom)||_cameraZoom<=0)return false;
        var marker=_canvas.Children.OfType<Border>().SingleOrDefault(c=>c.Tag is Guid id&&id==hit.Id);
        if(marker is null)return false;
        _trialDrag=new(hit.Id,prior,point,_cameraZoom,marker,Canvas.GetLeft(marker),Canvas.GetTop(marker),pointer);
        _trialDragDesired=prior;pointer?.Capture(_canvas);
        if(pointer is not null&&pointer.Captured!=_canvas){CancelTrialDrag();return false;}
        return true;
    }

    /// <summary>Move only the displayed marker; world units use the captured zoom and clamp to authored bounds.</summary>
    internal void UpdateTrialDrag(Point point)
    {
        if(_trialDrag is not {} drag)return;
        if(!double.IsFinite(point.X)||!double.IsFinite(point.Y))return;
        var delta=point-drag.PointerStart;
        _trialDragDesired=drag.Original with
        {
            PositionX=Math.Clamp(drag.Original.PositionX+delta.X/drag.Zoom,-10000,10000),
            PositionY=Math.Clamp(drag.Original.PositionY+delta.Y/drag.Zoom,-10000,10000)
        };
        Canvas.SetLeft(drag.Marker,drag.Left+(_trialDragDesired.PositionX-drag.Original.PositionX)*drag.Zoom);
        Canvas.SetTop(drag.Marker,drag.Top+(_trialDragDesired.PositionY-drag.Original.PositionY)*drag.Zoom);
    }

    /// <summary>Restore the unmodified display and release capture before any native edit or cancellation.</summary>
    internal bool CancelTrialDrag()
    {
        if(_trialDrag is not {} drag)return false;
        _trialDrag=null;
        Canvas.SetLeft(drag.Marker,drag.Left);Canvas.SetTop(drag.Marker,drag.Top);
        if(drag.Pointer?.Captured==_canvas)drag.Pointer.Capture(null);
        return true;
    }

    /// <summary>Commit exactly one live trial on release, using the same ownership and stale-pose checks as the dialog.</summary>
    internal bool FinishTrialDrag(Point point)
    {
        if(_trialDrag is not {} drag)return false;
        if(!double.IsFinite(point.X)||!double.IsFinite(point.Y)){CancelTrialDrag();return false;}
        UpdateTrialDrag(point);var desired=_trialDragDesired;
        CancelTrialDrag();
        if(RuntimePoseComparison.SameNative(drag.Original,desired))return true;
        bool applied=CanTrialPose(drag.Id)&&_runtimeService.TryApplyPreviewTrialPose(drag.Id,drag.Original,desired);
        ReportTrialPose(applied);
        return applied;
    }
}
