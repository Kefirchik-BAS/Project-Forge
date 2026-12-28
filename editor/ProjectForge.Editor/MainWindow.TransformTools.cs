using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Measures a screen-space offset in Avalonia logical pixels.</summary>
    private static double Distance(Point offset) => Math.Sqrt(offset.X * offset.X + offset.Y * offset.Y);

    private enum DragTool { Move, Rotate, Scale }
    private DragTool _tool;
    private ForgeSceneManifest? _beforeDrag;
    private Guid[] _dragSelection = [];
    private ForgeTransform2D[] _dragGroupTransforms = [];
    private IPointer? _captured;
    private Point _pivot;
    private double _startRadius;

    /// <summary>Uses the same screen dimensions for rendering, picking and transform handles.</summary>
    private Size MarkerSize(ForgeSceneEntity entity, ForgeTransform2D transform, SceneSpriteFrame? frame = null, SceneMarkerSprite? sprite = null,
        double? zoom = null)
    {
        var path = sprite.HasValue ? sprite.Value.Path : SceneSpriteAnimation.EditorSprite(entity);
        var bitmap = path is null ? null : GetSpriteBitmap(path, frame);
        var region = sprite.HasValue ? sprite.Value.Region : SceneSpriteRegion.Displayed(entity);
        var size = SpritePreviewGeometry.BaseSize(SceneSpriteRegion.Pixels(bitmap, region));
        double scale = zoom ?? _cameraZoom;
        return new Size(Math.Clamp(size.Width * transform.ScaleX * scale, 8, 640),
            Math.Clamp(size.Height * transform.ScaleY * scale, 8, 640));
    }

    /// <summary>Projects a world-space object center onto the viewport.</summary>
    private Point ScreenCenter(ForgeTransform2D t) => new(
        SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + t.PositionX * _cameraZoom,
        SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + t.PositionY * _cameraZoom);

    /// <summary>Positions handles outside the rotated marker with a fixed screen margin.</summary>
    private (Point Turn, Point Scale) Handles(ForgeSceneEntity entity, SceneSpriteFrame? frame = null)
    {
        var t = ForgeSceneTransform2D.Read(entity);
        var size = MarkerSize(entity, t, frame);
        var center = ScreenCenter(t);
        var (sin, cos) = Math.SinCos(t.RotationDegrees * Math.PI / 180);
        var y = size.Height / 2 + 19;
        var x = size.Width / 2 + 12;
        return (center + new Vector(y * sin, -y * cos),
            center + new Vector(x * cos - (y - 7) * sin, x * sin + (y - 7) * cos));
    }

    /// <summary>Draws both handles above the scene without intercepting canvas events.</summary>
    private void DrawHandles(ForgeSceneEntity entity, SceneSpriteFrame? frame = null)
    {
        var (turn, scale) = Handles(entity, frame);
        AddHandle(turn, true);
        AddHandle(scale, false);
    }

    private enum TransformHandleKind { Rotation, Scale }

    /// <summary>Creates a fixed-size high-contrast manipulation target.</summary>
    private void AddHandle(Point point, bool rotation)
    {
        var handle = new Border
        {
            Width = 16, Height = 16, IsHitTestVisible = false,
            Tag = rotation ? TransformHandleKind.Rotation : TransformHandleKind.Scale,
            CornerRadius = new CornerRadius(rotation ? 8 : 2),
            Background = new SolidColorBrush(Color.Parse(rotation ? "#FFAB74" : "#70DBEA")),
            BorderBrush = Brushes.Black, BorderThickness = new Thickness(2)
        };
        Canvas.SetLeft(handle, point.X - 8);
        Canvas.SetTop(handle, point.Y - 8);
        SceneCanvas.Children.Add(handle);
    }

    /// <summary>Prioritizes the selected object's controls over overlapping scene objects.</summary>
    private DragTool PickTool(ForgeSceneEntity entity, Point pointer)
    {
        var (turn, scale) = Handles(entity);
        if (Distance(pointer - turn) <= 11) return DragTool.Rotate;
        if (Distance(pointer - scale) <= 11) return DragTool.Scale;
        return DragTool.Move;
    }

    /// <summary>Captures one immutable baseline for all pointer samples in a gesture.</summary>
    private void BeginTransform(ForgeSceneEntity entity, Point pointer, DragTool tool)
    {
        _dragSelection = SelectedIds();
        if (!_dragSelection.Contains(entity.Id)) _dragSelection = [entity.Id];
        _tool = _dragSelection.Length > 1 ? DragTool.Move : tool;
        _beforeDrag = _currentScene;
        _dragGroupTransforms = _dragSelection.Length > 1 && _beforeDrag is not null
            ? _beforeDrag.Entities.Where(e => _dragSelection.Contains(e.Id)).Select(ForgeSceneTransform2D.Read).ToArray()
            : [];
        _dragEntityId = entity.Id;
        _dragStartPointer = pointer;
        _dragStartTransform = ForgeSceneTransform2D.Read(entity);
        _pivot = ScreenCenter(_dragStartTransform);
        _startRadius = Math.Max(1, Distance(pointer - _pivot));
    }

    /// <summary>Computes translation, signed rotation or proportional scale from screen coordinates.</summary>
    private ForgeTransform2D TransformAt(Point point, bool snap)
    {
        var t = _dragStartTransform;
        if (point == _dragStartPointer) return t;
        var delta = point - _dragStartPointer;
        var arm = point - _pivot;
        if (_tool == DragTool.Rotate)
        {
            var start = _dragStartPointer - _pivot;
            var angle = Math.Atan2(start.X * arm.Y - start.Y * arm.X,
                start.X * arm.X + start.Y * arm.Y) * 180 / Math.PI;
            var degrees = t.RotationDegrees + angle;
            return t with { RotationDegrees = snap ? Math.Round(degrees / 15) * 15 : degrees };
        }
        if (_tool == DragTool.Scale)
        {
            var ratio = Distance(arm) / _startRadius;
            var limit = 10 / Math.Max(t.ScaleX, t.ScaleY);
            var factor = Math.Min(limit, Math.Max(0.01, snap ? Math.Round(ratio * 10) / 10 : ratio));
            return t with { ScaleX = t.ScaleX * factor, ScaleY = t.ScaleY * factor };
        }
        var x = t.PositionX + delta.X / _cameraZoom;
        var y = t.PositionY + delta.Y / _cameraZoom;
        return t with
        {
            PositionX = Math.Clamp(snap ? SnapWorld(x) : x, -10000, 10000),
            PositionY = Math.Clamp(snap ? SnapWorld(y) : y, -10000, 10000)
        };
    }

    /// <summary>Previews a drag without modifying the undo or redo stacks.</summary>
    private void PreviewTransform(Point pointer, bool snap)
    {
        if (_beforeDrag is null) return;
        if (_dragGroupTransforms.Length > 1)
        {
            // Derive one shared delta from the clicked member's baseline, not individually snapped positions.
            var raw = pointer - _dragStartPointer;
            var dx = raw.X / _cameraZoom;
            var dy = raw.Y / _cameraZoom;
            if (snap && pointer != _dragStartPointer)
            {
                dx = SnapWorld((_dragStartTransform.PositionX + dx)) - _dragStartTransform.PositionX;
                dy = SnapWorld((_dragStartTransform.PositionY + dy)) - _dragStartTransform.PositionY;
            }
            (dx, dy) = LimitGroupDelta(_dragGroupTransforms, dx, dy);
            var ids = _dragSelection.ToHashSet();
            _currentScene = dx == 0 && dy == 0 ? _beforeDrag : _beforeDrag with
            {
                Entities = _beforeDrag.Entities.Select(entity => ids.Contains(entity.Id)
                    ? ForgeSceneTransform2D.Write(entity, GroupTranslation(ForgeSceneTransform2D.Read(entity), dx, dy))
                    : entity).ToArray()
            };
            // Group moves have no primary inspector target or transform handles. Reuse
            // the same exact-state marker guard as a pan; complex scenes still rebuild.
            if (!TryPanPlainScene()) RenderScene();
            return;
        }
        // The current draft still contains the previous preview, not the gesture baseline.
        // Rotate/scale must validate the marker against that exact previous geometry.
        ForgeTransform2D? previousTransform = _tool != DragTool.Move && _currentScene is { Entities.Length: >= 128 } previousScene &&
            previousScene.Entities.FirstOrDefault(e => e.Id == _dragEntityId) is { } previousEntity
                ? ForgeSceneTransform2D.Read(previousEntity) : null;
        var transform = TransformAt(pointer, snap);
        _currentScene = transform == _dragStartTransform ? _beforeDrag : _beforeDrag with
        {
            Entities = _beforeDrag.Entities.Select(entity => entity.Id == _dragEntityId
                ? ForgeSceneTransform2D.Write(entity, transform) : entity).ToArray()
        };
        UpdateTransformInspector(transform);
        if ((_tool != DragTool.Move && previousTransform is null) ||
            !TryMovePlainSceneMarkers(singleDrag: true, previousTransform: previousTransform))
            RenderScene();
    }

    /// <summary>Commits one undo entry or restores the original scene on cancellation.</summary>
    private void FinishTransform(bool cancel)
    {
        if (_beforeDrag is null) return;
        var baseline = _beforeDrag;
        _beforeDrag = null;
        var selection = _dragSelection;
        _dragSelection = [];
        _dragGroupTransforms = [];
        _dragEntityId = null;
        if (cancel) _currentScene = baseline;
        else if (!ReferenceEquals(baseline, _currentScene))
        {
            _history.Record((baseline, selection));
            UpdateHistoryMenu();
        }
        _captured?.Capture(null);
        _captured = null;
        RefreshHierarchy(selectionIds: selection);
    }

    /// <summary>Aborts an interrupted drag when another control takes the pointer.</summary>
    private void OnViewportCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_brushPointer == e.Pointer)
        {
            CancelSpritePlacement();
            return;
        }
        _isPanning = false;
        FinishBox(null);
        FinishTransform(true);
    }
}
