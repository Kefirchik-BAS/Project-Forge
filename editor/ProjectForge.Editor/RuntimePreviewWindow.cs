using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>
/// Presents the native ECS World state in a separate runtime preview window using the editor's 2D surface.
/// </summary>
internal sealed class RuntimePreviewWindow : Window
{
    private readonly string _projectDirectory;
    private readonly Canvas _canvas;
    private readonly Dictionary<string, Bitmap> _bitmaps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _invalidAssets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Creates a separate preview surface so the editor workspace remains available while the runtime runs.
    /// </summary>
    public RuntimePreviewWindow(string projectDirectory)
    {
        _projectDirectory = Path.GetFullPath(projectDirectory);
        Title = "Project Forge — Runtime Preview";
        Width = 960;
        Height = 640;
        MinWidth = 480;
        MinHeight = 320;
        Background = new SolidColorBrush(Color.Parse("#111820"));

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        layout.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));
        layout.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#202B37")),
            Padding = new Thickness(12, 8),
            Child = new TextBlock
            {
                Text = "NATIVE ECS RUNTIME  •  2D PREVIEW",
                Foreground = new SolidColorBrush(Color.Parse("#DCE5EF")),
                FontSize = 11,
                FontWeight = FontWeight.SemiBold
            }
        });
        _canvas = new Canvas
        {
            Background = new SolidColorBrush(Color.Parse("#151E28")),
            ClipToBounds = true
        };
        Grid.SetRow(_canvas, 1);
        layout.Children.Add(_canvas);
        Content = layout;
    }

    /// <summary>
    /// Draws a frame from Transform2D and Sprite2D values read directly from the native ECS World.
    /// </summary>
    public void Render(IReadOnlyList<RuntimeEntitySnapshot> entities)
    {
        if (!IsVisible || _canvas.Bounds.Width <= 0 || _canvas.Bounds.Height <= 0)
        {
            return;
        }

        _canvas.Children.Clear();
        DrawGrid();
        foreach (var entity in entities)
        {
            DrawEntity(entity);
        }
    }

    /// <summary>
    /// Draws a lightweight world grid behind runtime entities.
    /// </summary>
    private void DrawGrid()
    {
        const double spacing = 80;
        var width = _canvas.Bounds.Width;
        var height = _canvas.Bounds.Height;
        var stroke = new SolidColorBrush(Color.Parse("#263544"));
        for (var x = width / 2 % spacing; x < width; x += spacing)
        {
            _canvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(x, 0),
                EndPoint = new Point(x, height),
                Stroke = stroke,
                StrokeThickness = 1,
                IsHitTestVisible = false
            });
        }
        for (var y = height / 2 % spacing; y < height; y += spacing)
        {
            _canvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(0, y),
                EndPoint = new Point(width, y),
                Stroke = stroke,
                StrokeThickness = 1,
                IsHitTestVisible = false
            });
        }
    }

    /// <summary>
    /// Draws one native ECS entity using its current transform and optional project-local sprite.
    /// </summary>
    private void DrawEntity(RuntimeEntitySnapshot entity)
    {
        var transform = entity.Transform;
        var bitmap = entity.SpriteAssetPath is null ? null : GetBitmap(entity.SpriteAssetPath);
        var ratio = bitmap is null ? 64.0 / 36.0 : bitmap.PixelSize.Width / (double)bitmap.PixelSize.Height;
        var width = Math.Clamp((bitmap is null ? 64 : Math.Min(128, 64 * Math.Max(1, ratio))) * transform.ScaleX, 16, 320);
        var height = Math.Clamp((bitmap is null ? 36 : Math.Min(128, 64 * Math.Max(1, 1 / ratio))) * transform.ScaleY, 16, 320);

        Control content = bitmap is null
            ? new TextBlock
            {
                Text = entity.SpriteAssetPath is null ? entity.Id.ToString("N")[..8] : "Missing sprite",
                Foreground = Brushes.White,
                FontSize = 10,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            }
            : new Image
            {
                Source = bitmap,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(2),
                IsHitTestVisible = false
            };

        var marker = new Border
        {
            Width = width,
            Height = height,
            Background = new SolidColorBrush(Color.Parse(bitmap is null ? "#28617E" : "#18232D")),
            BorderBrush = new SolidColorBrush(Color.Parse("#72B7E8")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            RenderTransform = new RotateTransform(transform.RotationDegrees),
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            Child = content,
            IsHitTestVisible = false
        };

        Canvas.SetLeft(marker, _canvas.Bounds.Width / 2 + transform.PositionX - width / 2);
        Canvas.SetTop(marker, _canvas.Bounds.Height / 2 + transform.PositionY - height / 2);
        _canvas.Children.Add(marker);
    }

    /// <summary>
    /// Loads a bounded PNG/JPEG texture from the validated Assets/Sprites project directory.
    /// </summary>
    private Bitmap? GetBitmap(string assetPath)
    {
        if (_bitmaps.TryGetValue(assetPath, out var cached))
        {
            return cached;
        }
        if (_invalidAssets.Contains(assetPath) || !ForgeSceneSprite2D.IsValidAssetPath(assetPath))
        {
            return null;
        }

        try
        {
            var fullPath = Path.GetFullPath(Path.Combine(
                _projectDirectory,
                assetPath.Replace('/', Path.DirectorySeparatorChar)));
            var assetRoot = Path.GetFullPath(Path.Combine(_projectDirectory, "Assets", "Sprites")) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(assetRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            {
                _invalidAssets.Add(assetPath);
                return null;
            }

            var info = new FileInfo(fullPath);
            if (info.Length <= 0 || info.Length > 64L * 1024 * 1024)
            {
                _invalidAssets.Add(assetPath);
                return null;
            }

            using var stream = File.OpenRead(fullPath);
            var bitmap = new Bitmap(stream);
            if (bitmap.PixelSize.Width <= 0 || bitmap.PixelSize.Height <= 0 ||
                bitmap.PixelSize.Width > 8192 || bitmap.PixelSize.Height > 8192)
            {
                bitmap.Dispose();
                _invalidAssets.Add(assetPath);
                return null;
            }

            _bitmaps.Add(assetPath, bitmap);
            return bitmap;
        }
        catch
        {
            _invalidAssets.Add(assetPath);
            return null;
        }
    }

    /// <summary>
    /// Releases cached GPU-backed/decoded image resources when the preview window closes.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        foreach (var bitmap in _bitmaps.Values)
        {
            bitmap.Dispose();
        }
        _bitmaps.Clear();
        _invalidAssets.Clear();
        base.OnClosed(e);
    }
}
