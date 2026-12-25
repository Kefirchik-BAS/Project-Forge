using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only F9 overlay. Reuses its shapes independently of scene entities and the game HUD.</summary>
internal sealed class CameraInspectionOverlay : Canvas
{
    private readonly Border _bounds = Outline(Brushes.Orange);
    private readonly Border _zone = Outline(Brushes.LimeGreen);
    private readonly Border _target = Outline(Brushes.Gold);
    private readonly Border _horizontal = Outline(Brushes.DeepSkyBlue);
    private readonly Border _vertical = Outline(Brushes.DeepSkyBlue);
    private readonly TextBlock _caption = new()
    {
        Foreground = Brushes.White, FontSize = 12, TextWrapping = TextWrapping.Wrap
    };
    internal string? Caption => _caption.Text;

    /// <summary>Keep input, hit testing and viewport dimensions unchanged when inspection is on.</summary>
    internal CameraInspectionOverlay()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        IsVisible = false;
        Children.Add(_bounds);
        Children.Add(_zone);
        Children.Add(_horizontal);
        Children.Add(_vertical);
        Children.Add(_target);
        var label = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#DB141B27")),
            Padding = new Thickness(8, 5), CornerRadius = new CornerRadius(4), Child = _caption
        };
        SetLeft(label, 8);
        SetTop(label, 8);
        Children.Add(label);
    }

    /// <summary>Allocate each stroke only once, including thin axes for one-dimensional dead zones.</summary>
    private static Border Outline(IBrush brush) => new() { BorderBrush = brush, BorderThickness = new Thickness(1.5) };

    /// <summary>Place an outline in screen coordinates relative to the live camera center.</summary>
    private static void Place(Border shape, double x, double y, double width, double height)
    {
        shape.Width = Math.Max(2, width);
        shape.Height = Math.Max(2, height);
        SetLeft(shape, x - shape.Width / 2);
        SetTop(shape, y - shape.Height / 2);
    }

    /// <summary>Project world bounds, free movement area and the actual target into the visible viewport.</summary>
    internal void UpdateView(Size view, Point center, double zoom, CameraProfile profile, RuntimeEntitySnapshot? target)
    {
        double x = view.Width / 2, y = view.Height / 2;
        Place(_horizontal, x, y, 22, 2);
        Place(_vertical, x, y, 2, 22);
        _bounds.IsVisible = profile.Limited;
        if (profile.Limited)
            Place(_bounds, x + ((profile.Left + profile.Right) / 2 - center.X) * zoom,
                y + ((profile.Top + profile.Bottom) / 2 - center.Y) * zoom,
                (profile.Right - profile.Left) * zoom, (profile.Bottom - profile.Top) * zoom);
        _zone.IsVisible = target is not null && (profile.DeadWidth > 0 || profile.DeadHeight > 0);
        if (_zone.IsVisible)
            Place(_zone, x - profile.OffsetX * zoom, y - profile.OffsetY * zoom,
                profile.DeadWidth * zoom, profile.DeadHeight * zoom);
        _target.IsVisible = target is not null;
        if (target is not null)
            Place(_target, x + (target.Transform.PositionX - center.X) * zoom,
                y + (target.Transform.PositionY - center.Y) * zoom, 12, 12);
        _caption.MaxWidth = Math.Max(1, view.Width - 32);
        var name = target is null ? EditorLocalization.Get("CameraFree") :
            EditorLocalization.Format("CameraInspectTarget", target.Name);
        _caption.Text = name + "\n" + EditorLocalization.Format("CameraInspectStats", center.X, center.Y,
            zoom * 100, view.Width / zoom, view.Height / zoom);
    }
}
