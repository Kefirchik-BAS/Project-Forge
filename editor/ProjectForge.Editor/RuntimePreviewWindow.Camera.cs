using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private SceneCamera _authoredCamera;
    private Guid? _graphCameraTarget;
    private readonly Button _followCameraButton = new();
    private readonly Button _inspectCameraButton = new() { Padding = new Thickness(8, 3) };
    private readonly CameraInspectionOverlay _inspection = new();
    private bool _inspectRequested;
    internal string? CameraInspection => _inspection.IsVisible ? _inspection.Caption : null;
    private bool _followRequested;
    private bool _cameraTargetAvailable;
    private Point? _trackedCenter;
    internal bool FollowingCamera => _followRequested && _cameraTargetAvailable;

    /// <summary>Applies the destination scene's own camera after a world transition.</summary>
    private void ResetSceneCamera(SceneCamera camera)
    {
        _authoredCamera = camera;
        _graphCameraTarget = null;
        _cameraZoom = camera.Zoom;
        _cameraOffset = new Point(0, 0);
        _followRequested = camera.Target.HasValue;
        _cameraTargetAvailable = false;
        _trackedCenter = null;
    }

    /// <summary>World center shared by the Avalonia and native sprite render paths.</summary>
    internal Point CameraCenter => new(-_cameraOffset.X / _cameraZoom, -_cameraOffset.Y / _cameraZoom);
    internal double CameraZoom => _cameraZoom;

    /// <summary>Resolve the first matching live snapshot; free cameras never scan the scene.</summary>
    internal static RuntimeEntitySnapshot? FindFollowTarget(IReadOnlyList<RuntimeEntitySnapshot> snapshots, Guid? id)
    {
        return id.HasValue ? FindConfiguredFollowTarget(snapshots, id) : null;
    }

    /// <summary>Preserve the previous enumeration and first-match semantics for configured cameras.</summary>
    private static RuntimeEntitySnapshot? FindConfiguredFollowTarget(IReadOnlyList<RuntimeEntitySnapshot> snapshots, Guid? id)
        => snapshots.FirstOrDefault(e => e.Id == id);

    /// <summary>Centers on the live native transform; missing or disabled targets fall back to free view.</summary>
    private void UpdateFollowCamera(double elapsed)
    {
        ApplyCameraChanges();
        var targetId = _graphCameraTarget ?? _authoredCamera.Target;
        var target = FindFollowTarget(_lastSnapshot, targetId);
        _cameraTargetAvailable = target is not null;
        _followCameraButton.IsEnabled = _cameraTargetAvailable;
        if (FollowingCamera && target is not null)
        {
            var focus = new Point(target.Transform.PositionX, target.Transform.PositionY);
            var view = _viewportGrid.Bounds.Size;
            var center = _authoredCamera.Profile.Track(focus, _trackedCenter, view, _cameraZoom, elapsed);
            // Do not seed smoothing from the pre-layout zero-sized viewport.
            if (view.Width > 0 && view.Height > 0) _trackedCenter = center;
            _cameraOffset = new Point(-center.X * _cameraZoom, -center.Y * _cameraZoom);
        }
        else _trackedCenter = null;
        if (_inspection.IsVisible)
            _inspection.UpdateView(_viewportGrid.Bounds.Size, CameraCenter, _cameraZoom,
                _authoredCamera.Profile, FollowingCamera ? target : null);
        _followCameraButton.Content = EditorLocalization.Get(FollowingCamera ? "CameraFollowOn" : "CameraFollowOff");
    }

    /// <summary>Toggle inspection without advancing the simulation or publishing a gameplay input.</summary>
    private void ToggleCameraInspection()
    {
        if (_gameMode || _nativeHost?.IsVisible == true) return;
        _inspectRequested = !_inspectRequested;
        RefreshCameraInspection();
        Render(_lastSnapshot);
    }

    /// <summary>Native diagnostic surfaces cover the 2D viewport. Restore the guide on returning to 2D.</summary>
    private void RefreshCameraInspection()
    {
        _inspectCameraButton.IsEnabled = !_gameMode && _nativeHost?.IsVisible != true;
        _inspection.IsVisible = _inspectRequested && _inspectCameraButton.IsEnabled;
        _inspectCameraButton.Content = EditorLocalization.Get(_inspection.IsVisible ? "CameraInspectOn" : "CameraInspectOff");
    }

    /// <summary>Apply a graph event once. Free zoom keeps the same world point at the center.</summary>
    private void ApplyCameraChanges()
    {
        var changes = _runtimeService.TakeCameraChanges();
        if (changes.Reset) ResetSceneCamera(_authoredCamera);
        if (changes.Target is Guid id)
        {
            if (!_followRequested || (_graphCameraTarget ?? _authoredCamera.Target) != id)
                _trackedCenter = null;
            _graphCameraTarget = id;
            _followRequested = true;
        }
        if (changes.Percent is int percent)
        {
            var center = CameraCenter;
            _cameraZoom = percent / 100.0;
            _cameraOffset = new Point(-center.X * _cameraZoom, -center.Y * _cameraZoom);
        }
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
        _trackedCenter = null;
        _followCameraButton.Content = EditorLocalization.Get("CameraFollowOff");
    }
}
