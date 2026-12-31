using Avalonia;
using Avalonia.Input;
using Avalonia.Layout;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private IPointer? _overlayPointer;
    private Point _overlayStart;
    private bool _overlayMoved;

    /// <summary>Capture only the grip, leaving tool buttons and scene gestures independent.</summary>
    private void OnOverlayGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_overlayPointer != null || !e.GetCurrentPoint(StudioOverlayGrip).Properties.IsLeftButtonPressed) return;
        _overlayPointer = e.Pointer;
        _overlayStart = e.GetPosition(SceneCanvas);
        _overlayMoved = false;
        e.Pointer.Capture(StudioOverlayGrip);
        e.Handled = true;
    }

    /// <summary>Anchor to the nearest corner so the panel stays inside a resized viewport.</summary>
    private void OnOverlayGripMoved(object? sender, PointerEventArgs e)
    {
        if (e.Pointer != _overlayPointer) return;
        e.Handled = true;
        var point = e.GetPosition(SceneCanvas);
        var delta = point - _overlayStart;
        if (!_overlayMoved && delta.X * delta.X + delta.Y * delta.Y < 25) return;
        _overlayMoved = true;
        SetOverlayCorner(point.X >= SceneCanvas.Bounds.Width / 2, point.Y >= SceneCanvas.Bounds.Height / 2);
    }

    /// <summary>A short click cycles clockwise without requiring a precise drag.</summary>
    private void OnOverlayGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer != _overlayPointer || e.InitialPressMouseButton != MouseButton.Left) return;
        if (!_overlayMoved)
            SetOverlayCorner(StudioSceneTools.VerticalAlignment == VerticalAlignment.Top,
                StudioSceneTools.HorizontalAlignment == HorizontalAlignment.Right);
        _overlayPointer = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>Release gesture state when another control takes capture.</summary>
    private void OnOverlayGripLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_overlayPointer == e.Pointer) _overlayPointer = null;
    }

    /// <summary>Keep layout changes separate from project data and undo history.</summary>
    private void SetOverlayCorner(bool right, bool bottom)
    {
        StudioSceneTools.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        SpritePlacementHint.VerticalAlignment = bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        StudioSceneTools.VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
    }
}
