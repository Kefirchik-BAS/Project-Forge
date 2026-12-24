using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly SceneCamera _authoredCamera;
    private readonly Button _followCameraButton = new();
    private bool _followRequested;
    private bool _cameraTargetAvailable;
    internal bool FollowingCamera => _followRequested && _cameraTargetAvailable;

    /// <summary>World center shared by the Avalonia and native sprite render paths.</summary>
    internal Point CameraCenter => new(-_cameraOffset.X / _cameraZoom, -_cameraOffset.Y / _cameraZoom);
    internal double CameraZoom => _cameraZoom;

    /// <summary>Centers on the live native transform; missing or disabled targets fall back to free view.</summary>
    private void UpdateFollowCamera()
    {
        var target = _lastSnapshot.FirstOrDefault(entity => entity.Id == _authoredCamera.Target);
        _cameraTargetAvailable = target is not null;
        _followCameraButton.IsEnabled = _cameraTargetAvailable;
        if (FollowingCamera && target is not null)
            _cameraOffset = new Point(-target.Transform.PositionX * _cameraZoom, -target.Transform.PositionY * _cameraZoom);
        _followCameraButton.Content = EditorLocalization.Get(FollowingCamera ? "CameraFollowOn" : "CameraFollowOff");
    }

    /// <summary>Switches preview-only follow mode without editing the saved scene settings.</summary>
    internal void ToggleFollowCamera()
    {
        if (!_followCameraButton.IsEnabled) return;
        _followRequested = !FollowingCamera;
        Render(_lastSnapshot);
    }

    /// <summary>Manual pan and Fit All release the target while keeping the current camera view.</summary>
    private void ReleaseFollowCamera()
    {
        _followRequested = false;
        _followCameraButton.Content = EditorLocalization.Get("CameraFollowOff");
    }
}
