using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Open actions for the live preview; changes last only for this simulation.</summary>
    private void ShowPreviewMenu(Point point)
    {
        var hit = _lastSnapshot.LastOrDefault(entity =>
        {
            var appearance = entity.Presentation ?? SceneSpritePresentation.Default;
            var pos = appearance.Position(entity.Transform, CameraCenter);
            var center = new Point(_canvas.Bounds.Width / 2 + _cameraOffset.X + pos.X * _cameraZoom,
                _canvas.Bounds.Height / 2 + _cameraOffset.Y + pos.Y * _cameraZoom);
            var bitmap = entity.SpriteAssetPath is null ? null : GetBitmap(entity.SpriteAssetPath);
            var size = SpritePreviewGeometry.BaseSize(SceneSpriteRegion.Pixels(bitmap, entity.Region));
            double angle = -entity.Transform.RotationDegrees * Math.PI / 180;
            double dx = point.X - center.X, dy = point.Y - center.Y;
            double x = dx * Math.Cos(angle) - dy * Math.Sin(angle);
            double y = dx * Math.Sin(angle) + dy * Math.Cos(angle);
            return entity.Visible &&
                Math.Abs(x) <= Math.Clamp(size.Width * entity.Transform.ScaleX * _cameraZoom, 8, 640) / 2 &&
                Math.Abs(y) <= Math.Clamp(size.Height * entity.Transform.ScaleY * _cameraZoom, 8, 640) / 2;
        });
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
            Add("PreviewFocus", () =>
            {
                ReleaseFollowCamera();
                _cameraOffset = new Point(-hit.Transform.PositionX * _cameraZoom, -hit.Transform.PositionY * _cameraZoom);
                Render(_runtimeService.CaptureSnapshot());
            });
            Add("PreviewHide", () => { _runtimeService.SetPreviewVisibility(hit.Id, false); Render(_runtimeService.CaptureSnapshot()); });
        }
        Add("PreviewShowAll", () => { _runtimeService.RevealPreviewObjects(); Render(_runtimeService.CaptureSnapshot()); });
        Add("PreviewResetView", () => { ResetSceneCamera(_authoredCamera); Render(_runtimeService.CaptureSnapshot()); });
        menu.Open(_canvas);
    }
}
