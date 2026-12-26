using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Retain the managed visual for each sprite rendered in consecutive preview frames.</summary>
internal sealed class PreviewSpriteVisualPool
{
    private static readonly IBrush MissingBackground = new SolidColorBrush(Color.Parse("#416074"));
    private static readonly IBrush MissingBorder = new SolidColorBrush(Color.Parse("#9AC1CD"));
    private readonly Dictionary<Guid, Entry> _entries = new();
    private readonly HashSet<Guid> _used = new();

    /// <summary>Mark the start of a new frame; matched markers may remain attached.</summary>
    internal void BeginFrame() => _used.Clear();

    /// <summary>Refresh dynamic geometry and appearance without recreating a stable marker or image.</summary>
    internal Border Update(Guid id, Bitmap? bitmap, TileSourceRect? region, string fallback,
        SceneSpritePresentation appearance, double width, double height, double rotation, Point center, bool hasMaterial = false)
    {
        _used.Add(id);
        if (!_entries.TryGetValue(id, out var entry))
        {
            entry = new Entry(id);
            _entries.Add(id, entry);
        }
        var marker = entry.Marker;
        if (bitmap is not null)
        {
            // Recreate only when switching to an image or changing its blend mode. A source change
            // (including an animation crop or a newly allocated tint) reuses the existing Image.
            if (marker.Child is not Image image || entry.BlendMode != appearance.BlendMode)
            {
                image = new Image
                {
                    Stretch = Stretch.Fill, Margin = new Thickness(0), IsHitTestVisible = false,
                    RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative)
                };
                appearance.ApplyBlend(image);
                marker.Child = image;
                entry.Bitmap = null;
                entry.MirrorFlags = -1;
                marker.Background = Brushes.Transparent;
                marker.BorderThickness = new Thickness(0);
                marker.CornerRadius = new CornerRadius(0);
            }
            if (!ReferenceEquals(entry.Bitmap, bitmap) || entry.Region != region)
            {
                image.Source = SceneSpriteRegion.Image(bitmap, region);
                entry.Bitmap = bitmap;
                entry.Region = region;
            }
            if (entry.MirrorFlags != appearance.MirrorFlags)
            {
                image.RenderTransform = appearance.ImageMirror();
                entry.MirrorFlags = appearance.MirrorFlags;
            }
            entry.BlendMode = appearance.BlendMode;
        }
        else
        {
            if (marker.Child is not Viewbox { Child: TextBlock label })
            {
                label = new TextBlock { Foreground = Brushes.White, FontSize = 11,
                    TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
                marker.Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                    Margin = new Thickness(2), Child = label };
                marker.Background = MissingBackground;
                marker.BorderThickness = new Thickness(1);
                marker.CornerRadius = new CornerRadius(3);
            }
            if (hasMaterial)
            {
                if (entry.FallbackTint != appearance.TintRgb || marker.Background == MissingBackground)
                {
                    int rgb = appearance.TintRgb;
                    marker.Background = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
                    entry.FallbackTint = rgb;
                }
            }
            else marker.Background = MissingBackground;
            label.Text = fallback;
            label.MaxWidth = Math.Max(64, width - 6);
            entry.Bitmap = null;
            entry.Region = null;
        }
        marker.Width = width;
        marker.Height = height;
        marker.Opacity = appearance.Opacity;
        entry.Rotation.Angle = rotation;
        Canvas.SetLeft(marker, center.X - width / 2);
        Canvas.SetTop(marker, center.Y - height / 2);
        return marker;
    }

    /// <summary>Discard absent or hidden entities and their previous image references.</summary>
    internal void EndFrame()
    {
        if (_used.Count == _entries.Count) return;
        foreach (var id in _entries.Keys.Where(id => !_used.Contains(id)).ToArray()) _entries.Remove(id);
    }

    /// <summary>Forget visuals when the preview switches worlds or closes.</summary>
    internal void Clear() { _entries.Clear(); _used.Clear(); }

    private sealed class Entry
    {
        internal readonly RotateTransform Rotation = new();
        internal readonly Border Marker;
        internal Bitmap? Bitmap;
        internal TileSourceRect? Region;
        internal int MirrorFlags = -1, BlendMode = -1, FallbackTint = -1;
        /// <summary>Create one marker and rotation transform for the entity lifetime in this pool.</summary>
        internal Entry(Guid id) => Marker = new Border
        {
            BorderBrush = MissingBorder, RenderTransform = Rotation,
            RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative), Tag = id, IsHitTestVisible = false
        };
    }
}
