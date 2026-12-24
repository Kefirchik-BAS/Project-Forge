using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Globalization;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Returns the eight layer toggles in bit order.</summary>
    private CheckBox[] CollisionFilters() =>
        [ColliderFilter1, ColliderFilter2, ColliderFilter3, ColliderFilter4,
         ColliderFilter5, ColliderFilter6, ColliderFilter7, ColliderFilter8];

    /// <summary>Restores local size and reflects the saved mask, without creating components on selection.</summary>
    private void RefreshCollider(ForgeSceneEntity? entity)
    {
        ColliderPanel.IsEnabled = entity is not null;
        var shape = entity is null ? null : SceneBox2D.Read(entity);
        var path = entity is null ? null : SceneSpriteAnimation.EditorSprite(entity);
        var image = path is null ? null : GetSpriteBitmap(path);
        var ratio = image is null ? 64.0 / 36 : (double)image.PixelSize.Width / image.PixelSize.Height;
        var w = image is null ? 64 : Math.Min(128, 64 * Math.Max(1, ratio));
        var h = image is null ? 36 : Math.Min(128, 64 * Math.Max(1, 1 / ratio));
        ColliderW.Text = (shape?.Width ?? Math.Min(w, h * ratio)).ToString("G", CultureInfo.CurrentCulture);
        ColliderH.Text = (shape?.Height ?? Math.Min(h, w / ratio)).ToString("G", CultureInfo.CurrentCulture);
        ColliderOffsetX.Text = (shape?.OffsetX ?? 0).ToString("G", CultureInfo.CurrentCulture);
        ColliderOffsetY.Text = (shape?.OffsetY ?? 0).ToString("G", CultureInfo.CurrentCulture);
        ColliderLayerChoice.SelectedIndex = (shape?.Layer ?? 1) - 1;
        var toggles = CollisionFilters();
        for (int i = 0; i < toggles.Length; i++)
            toggles[i].IsChecked = ((shape?.CollidesWith ?? 255) & (1 << i)) != 0;
        ColliderState.Text = EditorLocalization.Get(shape is null ? "NoCollider" : shape.Value.Mask is null ? "BoxShape" : "MaskShape");
        ColliderRemove.IsEnabled = shape.HasValue;
        ColliderAuto.IsEnabled = image is not null;
    }

    /// <summary>Parses both decimal separators, rejecting infinities and out-of-range values.</summary>
    private static bool BoxDimension(string? input, out double value) =>
        double.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && value is >= 0.1 and <= 20000;

    /// <summary>Allows signed local centers with either decimal separator.</summary>
    private static bool BoxOffset(string? input, out double value) =>
        double.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out value) && value is >= -10000 and <= 10000;

    /// <summary>Commits a shape only after the user applies the edit.</summary>
    private async void OnColliderClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _selectedEntityId is not Guid id) return;
        var entity = scene.Entities.FirstOrDefault(e => e.Id == id);
        if (entity is null) return;
        SceneBox2D? next = null;
        if (sender != ColliderRemove)
        {
            if (!BoxDimension(ColliderW.Text, out var width) || !BoxDimension(ColliderH.Text, out var height))
            {
                SetStatus(EditorLocalization.Get("BoxRange"));
                return;
            }
            if (!BoxOffset(ColliderOffsetX.Text, out var offsetX) || !BoxOffset(ColliderOffsetY.Text, out var offsetY) ||
                ColliderLayerChoice.SelectedIndex is < 0 or > 7)
            {
                SetStatus(EditorLocalization.Get("ColliderSettingsRange"));
                return;
            }
            int layer = ColliderLayerChoice.SelectedIndex + 1, filter = 0;
            var toggles = CollisionFilters();
            for (int i = 0; i < toggles.Length; i++)
                if (toggles[i].IsChecked == true) filter |= 1 << i;
            var mask = SceneBox2D.Read(entity)?.Mask;
            if (sender == ColliderAuto || sender == ColliderPaint)
            {
                var path = SceneSpriteAnimation.EditorSprite(entity);
                var bitmap = path is null ? null : GetSpriteBitmap(path);
                try { mask = await EditMask(bitmap, mask, sender == ColliderAuto, width / height); }
                catch (Exception ex) { ReportError(EditorLocalization.Get("MaskShape"), ex); return; }
                if (mask is null || !ReferenceEquals(scene, _currentScene) || id != _selectedEntityId) return;
            }
            if (sender == ColliderRect) mask = null;
            next = new SceneBox2D(width, height, mask, offsetX, offsetY, layer, filter);
        }
        if (SceneBox2D.Read(entity) == next) return;
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == id ? SceneBox2D.Write(e, next) : e).ToArray() };
        RefreshHierarchy(id);
        SetStatus(EditorLocalization.Get("ShapeSaved"));
    }

    /// <summary>Draws the same oriented pieces used by the movement solver.</summary>
    private void DrawCollider(ForgeSceneEntity entity, ForgeTransform2D transform)
    {
        if (SceneBox2D.Read(entity) is not { } shape || (!IsSelected(entity.Id) && ShowBoxes.IsChecked != true)) return;
        foreach (var piece in shape.Parts(transform))
        {
            var outline = new Border
            {
                Width = 2 * piece.HalfX * _cameraZoom, Height = 2 * piece.HalfY * _cameraZoom,
                BorderThickness = new Thickness(1), BorderBrush = Brushes.Aquamarine,
                Background = new SolidColorBrush(Color.Parse("#2038FFD4")), IsHitTestVisible = false,
                RenderTransform = new RotateTransform(transform.RotationDegrees),
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative)
            };
            Canvas.SetLeft(outline, SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + piece.Center.X * _cameraZoom - outline.Width / 2);
            Canvas.SetTop(outline, SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + piece.Center.Y * _cameraZoom - outline.Height / 2);
            SceneCanvas.Children.Add(outline);
        }
    }

    /// <summary>Changes only the visibility of unselected collider outlines.</summary>
    private void OnShowBoxes(object? sender, RoutedEventArgs args) => RenderScene();

    /// <summary>Rasterizes a closed contour by even-odd crossings through cell centers.</summary>
    internal static void StampPolygon(char[] cells, IReadOnlyList<Point> vertices, bool erase)
    {
        const int n = SceneBox2D.Side;
        if (vertices.Count < 3) return;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            bool inside = false;
            var a = vertices[^1];
            foreach (var b in vertices)
            {
                if ((a.Y > y + 0.5) != (b.Y > y + 0.5) &&
                    x + 0.5 < a.X + (b.X - a.X) * (y + 0.5 - a.Y) / (b.Y - a.Y))
                    inside = !inside;
                a = b;
            }
            if (inside) cells[y * n + x] = erase ? '0' : '1';
        }
    }

    /// <summary>Edits a private 32 by 32 mask over the sprite. Closing or cancelling discards the draft.</summary>
    private async Task<string?> EditMask(Bitmap? bitmap, string? original, bool auto, double ratio)
    {
        const int n = SceneBox2D.Side;
        var cells = (original ?? new string('0', n * n)).ToCharArray();
        var dialog = new Window
        {
            Title = EditorLocalization.Get("MaskShape"), Width = 550, Height = 700,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.Parse("#242938"))
        };
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 6 };
        dialog.Content = new ScrollViewer { Content = panel };
        var board = new Canvas { Width = 448 * Math.Min(1, ratio), Height = 448 * Math.Min(1, 1 / ratio),
            Background = new SolidColorBrush(Color.Parse("#171B27")), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        double cw = board.Width / n, ch = board.Height / n;
        if (bitmap != null) board.Children.Add(new Image { Source = bitmap, Width = board.Width, Height = board.Height,
            Stretch = Stretch.Fill, IsHitTestVisible = false });
        var tiles = new Border[n * n];
        var fill = new SolidColorBrush(Color.Parse("#883CE7C1"));
        var line = new SolidColorBrush(Color.Parse("#409EABC7"));
        for (int i = 0; i < tiles.Length; i++)
        {
            var tile = new Border { Width = cw, Height = ch, BorderBrush = line,
                BorderThickness = new Thickness(0.5), IsHitTestVisible = false };
            Canvas.SetLeft(tile, i % n * cw);
            Canvas.SetTop(tile, i / n * ch);
            board.Children.Add(tile);
            tiles[i] = tile;
        }
        var threshold = new Slider { Minimum = 1, Maximum = 255, Value = 64, Width = 125 };
        var tools = new WrapPanel();
        var apply = new Button { Name = "CommitMask", Content = EditorLocalization.Get("MaskApply") };
        var erase = new CheckBox { Content = EditorLocalization.Get("Eraser") };
        var vertices = new List<Point>();
        var overlay = new Canvas { Width = board.Width, Height = board.Height, IsHitTestVisible = false };
        board.Children.Add(overlay);
        var polygon = new CheckBox { Content = EditorLocalization.Get("PolygonTool") };
        var finish = new Button { Content = EditorLocalization.Get("CloseContour"), IsEnabled = false };
        var history = new List<char[]>();
        // Keep the draft undo stack bounded, with one snapshot per stroke.
        void SaveStroke()
        {
            if (history.Count >= 64) history.RemoveAt(0);
            history.Add((char[])cells.Clone());
        }
        // Refresh the overlay after a bulk edit.
        void Refresh()
        {
            for (int i = 0; i < cells.Length; i++) tiles[i].Background = cells[i] == '1' ? fill : null;
            apply.IsEnabled = cells.Contains('1') && vertices.Count == 0;
        }
        // Show the pending contour above the mask without committing intermediate points.
        void RedrawContour()
        {
            overlay.Children.Clear();
            for (int i = 0; i < vertices.Count; i++)
            {
                var a = new Point(vertices[i].X * cw, vertices[i].Y * ch);
                var next = vertices[(i + 1) % vertices.Count];
                overlay.Children.Add(new Avalonia.Controls.Shapes.Line
                {
                    StartPoint = a, EndPoint = new Point(next.X * cw, next.Y * ch),
                    Stroke = Brushes.Orange, StrokeThickness = 2
                });
                var dot = new Border { Background = Brushes.White, Width = 6, Height = 6 };
                Canvas.SetLeft(dot, a.X - 3);
                Canvas.SetTop(dot, a.Y - 3);
                overlay.Children.Add(dot);
            }
            finish.IsEnabled = vertices.Count >= 3;
            apply.IsEnabled = vertices.Count == 0 && cells.Contains('1');
        }
        polygon.Click += (_, _) => { vertices.Clear(); RedrawContour(); };
        finish.Click += (_, _) =>
        {
            SaveStroke();
            StampPolygon(cells, vertices, erase.IsChecked == true);
            vertices.Clear();
            RedrawContour();
            Refresh();
        };
        // Add an action to the compact tools row.
        Button Tool(string key, Action action)
        {
            var button = new Button { Content = EditorLocalization.Get(key), Margin = new Thickness(2) };
            button.Click += (_, _) => action();
            tools.Children.Add(button);
            return button;
        }
        Tool("AutoShape", () =>
        {
            if (bitmap is null) return;
            try { var mask = SceneBox2D.FromAlpha(bitmap, (int)threshold.Value); SaveStroke(); cells = mask.ToCharArray(); Refresh(); }
            catch (Exception ex) { ReportError(EditorLocalization.Get("MaskShape"), ex); }
        }).IsEnabled = bitmap is not null;
        Tool("ClearShape", () => { SaveStroke(); Array.Fill(cells, '0'); Refresh(); });
        Tool("FillShape", () => { SaveStroke(); Array.Fill(cells, '1'); Refresh(); });
        Tool("UndoStroke", () => { if (vertices.Count > 0) { vertices.RemoveAt(vertices.Count - 1); RedrawContour(); return; } if (history.Count > 0) { cells = history[^1]; history.RemoveAt(history.Count - 1); Refresh(); } });
        var controls = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        controls.Children.Add(new TextBlock { Text = EditorLocalization.Get("AlphaThreshold"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        controls.Children.Add(threshold);
        controls.Children.Add(erase);
        panel.Children.Add(controls);
        panel.Children.Add(tools);
        var shapeRow = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10 };
        shapeRow.Children.Add(polygon);
        shapeRow.Children.Add(finish);
        panel.Children.Add(shapeRow);
        panel.Children.Add(board);
        var footer = new WrapPanel();
        footer.Children.Add(apply);
        var cancel = new Button { Content = EditorLocalization.Get("CloseMask"), Margin = new Thickness(6,0) };
        footer.Children.Add(cancel);
        panel.Children.Add(footer);
        string? result = null;
        cancel.Click += (_, _) => dialog.Close();
        apply.Click += (_, _) => { result = new string(cells); dialog.Close(); };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        bool painting = false, clearing = false;
        int lastX = -1, lastY = -1;
        // Interpolate fast mouse motions to avoid gaps in a stroke.
        void Paint(Point at)
        {
            int x = Math.Clamp((int)(at.X / cw), 0, n - 1), y = Math.Clamp((int)(at.Y / ch), 0, n - 1);
            if (lastX < 0) { lastX = x; lastY = y; }
            int steps = Math.Max(1, Math.Max(Math.Abs(x - lastX), Math.Abs(y - lastY)));
            for (int j = 1; j <= steps; j++)
            {
                int index = (int)Math.Round(lastY + (y - lastY) * (double)j / steps) * n +
                            (int)Math.Round(lastX + (x - lastX) * (double)j / steps);
                cells[index] = clearing ? '0' : '1';
                tiles[index].Background = clearing ? null : fill;
            }
            lastX = x; lastY = y;
            apply.IsEnabled = cells.Contains('1') && vertices.Count == 0;
        }
        board.PointerPressed += (_, e) =>
        {
            if (polygon.IsChecked == true)
            {
                var at = e.GetPosition(board);
                if (e.GetCurrentPoint(board).Properties.IsRightButtonPressed)
                {
                    if (vertices.Count > 0) vertices.RemoveAt(vertices.Count - 1);
                }
                else if (vertices.Count < 256) vertices.Add(new Point(at.X / cw, at.Y / ch));
                RedrawContour();
                return;
            }
            SaveStroke();
            clearing = erase.IsChecked == true || e.GetCurrentPoint(board).Properties.IsRightButtonPressed;
            lastX = -1; painting = true;
            e.Pointer.Capture(board);
            Paint(e.GetPosition(board));
        };
        board.PointerMoved += (_, e) => { if (painting) Paint(e.GetPosition(board)); };
        board.PointerReleased += (_, e) => { painting = false; e.Pointer.Capture(null); };
        board.PointerCaptureLost += (_, _) => painting = false;
        if (auto && bitmap != null) { SaveStroke(); cells = SceneBox2D.FromAlpha(bitmap, 64).ToCharArray(); }
        Refresh();
        await dialog.ShowDialog(this);
        return result;
    }
}
