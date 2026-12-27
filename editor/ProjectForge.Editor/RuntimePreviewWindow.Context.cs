using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Pick the topmost actually drawn sprite marker, respecting the visible bounds, rotation and render order.</summary>
    internal RuntimeEntitySnapshot? PickRenderedEntity(Point point)
    {
        if(_gameMode||IsNativeRendererVisible||!new Rect(_canvas.Bounds.Size).Contains(point))return null;
        for(int i=_canvas.Children.Count-1;i>=0;i--)
        {
            if(_canvas.Children[i] is not Border{Tag:Guid id,IsVisible:true,RenderTransform:Avalonia.Media.RotateTransform rotation} marker||
                marker.Opacity<=0||!double.IsFinite(marker.Width)||!double.IsFinite(marker.Height))continue;
            double left=Canvas.GetLeft(marker),top=Canvas.GetTop(marker);
            double dx=point.X-left-marker.Width/2,dy=point.Y-top-marker.Height/2;
            double angle=-rotation.Angle*Math.PI/180,cos=Math.Cos(angle),sin=Math.Sin(angle);
            if(Math.Abs(dx*cos-dy*sin)<=marker.Width/2&&Math.Abs(dx*sin+dy*cos)<=marker.Height/2)
                return _lastSnapshot.SingleOrDefault(entity=>entity.Id==id&&entity.Visible);
        }
        return null;
    }

    /// <summary>Open actions for the live preview; changes last only for this simulation unless explicitly transferred.</summary>
    private void ShowPreviewMenu(Point point)=>BuildPreviewMenu(point).Open(_canvas);

    /// <summary>Build the context menu from the rendered entity under the pointer, not from stale scene order.</summary>
    internal ContextMenu BuildPreviewMenu(Point point)
    {
        var hit=PickRenderedEntity(point);
        var menu = new ContextMenu();
        void Add(string key, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = EditorLocalization.Get(key), IsEnabled = enabled };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(_paused ? "ButtonResume" : "ButtonPause", () => PauseRequested?.Invoke(this, new Avalonia.Interactivity.RoutedEventArgs()));
        if (hit is not null)
        {
            menu.Items.Add(new MenuItem { Header = hit.Name, IsEnabled = false });
            if(_paused&&_poseBaseline?.Any(e=>e.Id==hit.Id)==true)
            {
                Add("RuntimePoseInspectObject",()=>OpenPoseComparison(hit.Id));
                if(_appearanceBaseline is not null)Add("RuntimeAppearanceInspectObject",()=>OpenAppearanceComparison(hit.Id));
                if(_appearanceTrialAllowed is not null)Add("RuntimeAppearanceTrialTitle",()=>OpenTrialAppearance(hit),CanTrialAppearance(hit.Id));
                if(_lightingBaseline?.Lights.Any(e=>e.Id==hit.Id)==true)
                {
                    Add("RuntimeLightingInspectObject",()=>OpenLightingComparison(hit.Id));
                    if(_lightingTrialAllowed is not null)Add("RuntimeLightingTrialTitle",()=>OpenTrialLighting(new(hit.Id)),CanTrialLighting(new(hit.Id)));
                }
                if(_poseTrialAllowed is not null)Add("RuntimePoseTrialTitle",()=>OpenTrialPose(hit),CanTrialPose(hit.Id));
            }
            Add("PreviewFocus", () =>
            {
                ReleaseFollowCamera();
                _cameraOffset = new Point(-hit.Transform.PositionX * _cameraZoom, -hit.Transform.PositionY * _cameraZoom);
                Render(_runtimeService.CaptureSnapshot());
            });
            Add("PreviewHide", () => { _runtimeService.SetPreviewVisibility(hit.Id, false); Render(_runtimeService.CaptureSnapshot()); });
        }
        if(_paused&&_poseTrialAllowed is not null)
        {
            Add("RuntimePoseTrialUndo",()=>MoveTrialPose(false),CanMoveTrialPose(false));
            Add("RuntimePoseTrialRedo",()=>MoveTrialPose(true),CanMoveTrialPose(true));
        }
        if(_paused&&_appearanceTrialAllowed is not null)
        {
            Add("RuntimeAppearanceTrialUndo",()=>MoveTrialAppearance(false),CanMoveTrialAppearance(false));
            Add("RuntimeAppearanceTrialRedo",()=>MoveTrialAppearance(true),CanMoveTrialAppearance(true));
        }
        if(_paused&&_lightingTrialAllowed is not null)
        {
            Add("RuntimeLightingTrialUndo",()=>MoveTrialLighting(false),CanMoveTrialLighting(false));
            Add("RuntimeLightingTrialRedo",()=>MoveTrialLighting(true),CanMoveTrialLighting(true));
        }
        Add("PreviewShowAll", () => { _runtimeService.RevealPreviewObjects(); Render(_runtimeService.CaptureSnapshot()); });
        Add("PreviewResetView", () => { ResetSceneCamera(_authoredCamera); Render(_runtimeService.CaptureSnapshot()); });
        return menu;
    }
}
