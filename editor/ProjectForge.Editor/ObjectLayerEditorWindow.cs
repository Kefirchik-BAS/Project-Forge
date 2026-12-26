using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Edits a detached object draft using local axes. Changes are committed only on Save.</summary>
internal sealed class ObjectLayerEditorWindow : Window
{
    private readonly Canvas _view = new() { Width = 600, Height = 410, Background = new SolidColorBrush(Color.Parse("#192332")), ClipToBounds = true };
    private readonly ComboBox _layers = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _values = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ForgeTransform2D _original;
    private readonly Bitmap? _bitmap;
    private readonly TileSourceRect? _region;
    private readonly Size _spriteSize;
    private ForgeTransformHolder _pose;
    private SceneBox2D? _box;
    private readonly double _scale;
    private bool _drag;
    private Point _start;
    private ForgeTransformHolder _startPose;
    private SceneBox2D? _startBox;
    private Rect _startRect;
    private int _handle;
    private int Layer => _layers.SelectedIndex;

    private readonly record struct ForgeTransformHolder(ForgeTransform2D Value);

    /// <summary>Build a local-axis view of the existing transform, sprite and collider.</summary>
    internal ObjectLayerEditorWindow(ForgeSceneEntity entity, Bitmap? bitmap)
    {
        Title = EditorLocalization.Get("EditObjectLayers") + " · " + entity.Name;
        Width = 820; Height = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _original = ForgeSceneTransform2D.Read(entity);
        _pose = new(_original); _box = SceneBox2D.Read(entity); _bitmap = bitmap; _region = SceneSpriteRegion.Read(entity);
        _spriteSize = SpritePreviewGeometry.BaseSize(SceneSpriteRegion.Pixels(bitmap, SceneSpriteRegion.Read(entity)));
        double extent = Math.Max(100, Math.Max(_spriteSize.Width * _original.ScaleX, _spriteSize.Height * _original.ScaleY));
        if (_box is { } b) extent = Math.Max(extent, Math.Max((Math.Abs(b.OffsetX) * 2 + b.Width) * _original.ScaleX,
            (Math.Abs(b.OffsetY) * 2 + b.Height) * _original.ScaleY));
        _scale = Math.Min(1, 330 / extent);
        var labels = new List<string> { EditorLocalization.Get("ObjectLayerTransform") };
        if (ForgeSceneSprite2D.ReadAssetPath(entity) is not null) labels.Add(EditorLocalization.Get("ObjectLayerSprite"));
        if (_box.HasValue) labels.Add(EditorLocalization.Get("ObjectLayerCollider"));
        _layers.ItemsSource = labels;
        // Collider may be the second entry when there is no sprite.
        _colliderIndex = _box.HasValue ? labels.Count - 1 : -1;
        _spriteIndex = ForgeSceneSprite2D.ReadAssetPath(entity) is not null ? 1 : -1;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,190"), Margin = new Thickness(12) };
        var border = new Border { Child = _view, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        grid.Children.Add(border);
        var side = new StackPanel { Spacing = 10, Margin = new Thickness(10, 0, 0, 0) };
        Grid.SetColumn(side, 1); grid.Children.Add(side); Content = grid;
        side.Children.Add(new TextBlock { Text = EditorLocalization.Get("ObjectLayerSelect") });
        side.Children.Add(_layers);
        side.Children.Add(new TextBlock { Text = EditorLocalization.Get("ObjectLayerHelp"), TextWrapping = TextWrapping.Wrap });
        side.Children.Add(_values);
        var save = new Button { Content = EditorLocalization.Get("ButtonSave"), HorizontalAlignment = HorizontalAlignment.Stretch };
        var cancel = new Button { Content = EditorLocalization.Get("Cancel"), HorizontalAlignment = HorizontalAlignment.Stretch };
        save.Click += (_, _) => Close((ForgeSceneTransform2D.Write(entity, _pose.Value), _box));
        cancel.Click += (_, _) => Close();
        side.Children.Add(save); side.Children.Add(cancel);
        _layers.SelectionChanged += (_, _) => { if (!_drag) Draw(); };
        _view.PointerPressed += OnPressed;
        _view.PointerMoved += OnMoved;
        _view.PointerReleased += (_, _) => { _drag = false; };
        _view.PointerCaptureLost += (_, _) => { _drag = false; };
        _layers.SelectedIndex = 0;
        Draw();
    }

    private readonly int _colliderIndex, _spriteIndex;

    /// <summary>Convert the selected layer's local dimensions into view coordinates.</summary>
    private Rect BoundsFor(int layer)
    {
        var t = _pose.Value;
        double x = 300 + (t.PositionX - _original.PositionX) * _scale;
        double y = 205 + (t.PositionY - _original.PositionY) * _scale;
        double w = _spriteSize.Width * t.ScaleX * _scale, h = _spriteSize.Height * t.ScaleY * _scale;
        if (layer == _colliderIndex && _box is { } b)
        {
            x += b.OffsetX * t.ScaleX * _scale; y += b.OffsetY * t.ScaleY * _scale;
            w = b.Width * t.ScaleX * _scale; h = b.Height * t.ScaleY * _scale;
        }
        return new Rect(x - w / 2, y - h / 2, w, h);
    }

    /// <summary>Draw the selected outline and eight resize handles over the local-axis preview.</summary>
    private void Draw()
    {
        _view.Children.Clear();
        var sprite = BoundsFor(-2);
        if (_bitmap is not null)
        {
            var image = new Image { Source = SceneSpriteRegion.Image(_bitmap, _region), Width = sprite.Width, Height = sprite.Height, Stretch = Stretch.Fill, Opacity = .8 };
            Canvas.SetLeft(image, sprite.X); Canvas.SetTop(image, sprite.Y); _view.Children.Add(image);
        }
        if (_box.HasValue) Outline(BoundsFor(_colliderIndex), Brushes.Orange, false);
        var rect = BoundsFor(Layer);
        Outline(rect, Brushes.DeepSkyBlue, true);
        _values.Text = Layer == _colliderIndex && _box is { } b
            ? $"X {b.OffsetX:F1}   Y {b.OffsetY:F1} | W {b.Width:F1}   H {b.Height:F1}"
            : $"X {_pose.Value.PositionX:F1}   Y {_pose.Value.PositionY:F1} | Scale {_pose.Value.ScaleX:F2} × {_pose.Value.ScaleY:F2}";
    }

    /// <summary>Draw an outline and optional handles using hit-test-independent visuals.</summary>
    private void Outline(Rect r, IBrush brush, bool handles)
    {
        var border = new Border { Width = r.Width, Height = r.Height, BorderBrush = brush,
            BorderThickness = new Thickness(2), IsHitTestVisible = false };
        Canvas.SetLeft(border, r.X); Canvas.SetTop(border, r.Y); _view.Children.Add(border);
        if (!handles) return;
        foreach (var p in Handles(r))
        {
            var dot = new Border { Width = 8, Height = 8, Background = brush, IsHitTestVisible = false };
            Canvas.SetLeft(dot, p.X - 4); Canvas.SetTop(dot, p.Y - 4); _view.Children.Add(dot);
        }
    }

    /// <summary>Keep handle ordering consistent with the drag calculations.</summary>
    private static Point[] Handles(Rect r) =>
        [r.TopLeft, new(r.Center.X, r.Top), r.TopRight, new(r.Right, r.Center.Y),
         r.BottomRight, new(r.Center.X, r.Bottom), r.BottomLeft, new(r.Left, r.Center.Y)];

    /// <summary>Pick a handle or begin translating the selected layer.</summary>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_view).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(_view); var r = BoundsFor(Layer);
        int index = Array.FindIndex(Handles(r), h => (h.X - p.X) * (h.X - p.X) + (h.Y - p.Y) * (h.Y - p.Y) <= 100);
        if (index < 0 && !r.Contains(p)) return;
        _handle = index; _start = p; _startRect = r; _startPose = _pose; _startBox = _box;
        _drag = true; e.Pointer.Capture(_view); e.Handled = true;
    }

    /// <summary>Apply bounded changes to the draft while dragging.</summary>
    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (!_drag) return;
        var delta = e.GetPosition(_view) - _start;
        var t = _startPose.Value;
        if (_handle < 0)
        {
            if (Layer == _colliderIndex && _startBox is { } b)
                _box = b with { OffsetX = Math.Clamp(b.OffsetX + delta.X / (_scale * t.ScaleX), -10000, 10000),
                    OffsetY = Math.Clamp(b.OffsetY + delta.Y / (_scale * t.ScaleY), -10000, 10000) };
            else _pose = new(t with { PositionX = t.PositionX + delta.X / _scale, PositionY = t.PositionY + delta.Y / _scale });
        }
        else
        {
            bool west = _handle is 0 or 6 or 7, east = _handle is 2 or 3 or 4;
            bool north = _handle is 0 or 1 or 2, south = _handle is 4 or 5 or 6;
            double w = Math.Max(2, _startRect.Width + (east ? delta.X : west ? -delta.X : 0));
            double h = Math.Max(2, _startRect.Height + (south ? delta.Y : north ? -delta.Y : 0));
            if (Layer == _colliderIndex && _startBox is { } b)
            {
                double width = Math.Clamp(w / (_scale * t.ScaleX), .1, 20000);
                double height = Math.Clamp(h / (_scale * t.ScaleY), .1, 20000);
                _box = b with { Width = width, Height = height,
                    OffsetX = Math.Clamp(b.OffsetX + (west ? -1 : east ? 1 : 0) * (width - b.Width) / 2, -10000, 10000),
                    OffsetY = Math.Clamp(b.OffsetY + (north ? -1 : south ? 1 : 0) * (height - b.Height) / 2, -10000, 10000) };
            }
            else _pose = new(t with { ScaleX = Math.Clamp(w / (_spriteSize.Width * _scale), .01, 100),
                ScaleY = Math.Clamp(h / (_spriteSize.Height * _scale), .01, 100) });
        }
        Draw();
    }
}
