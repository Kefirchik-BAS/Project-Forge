using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Temporary Avalonia adapter for the independent GameUI layout; no gameplay input is intercepted.</summary>
internal sealed class HudPreviewCanvas : Canvas
{
    private HudDocument? _document;

    /// <summary>Creates a passive overlay that recomputes only on document or viewport size changes.</summary>
    internal HudPreviewCanvas()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        SizeChanged += (_, _) => Redraw();
    }

    /// <summary>Replaces the authored document on level change, never rebuilding a static HUD each frame.</summary>
    internal void SetDocument(HudDocument document)
    {
        if (ReferenceEquals(_document, document)) return;
        _document = document;
        Redraw();
    }

    /// <summary>Draws the renderer-neutral layout without world-camera transforms.</summary>
    private void Redraw()
    {
        Children.Clear();
        if (_document is null) return;
        foreach (var placement in HudLayout.Arrange(_document, Bounds.Width, Bounds.Height))
        {
            var item = placement.Element;
            var alignment = item.Anchor switch
            {
                HudAnchor.TopRight or HudAnchor.BottomRight => TextAlignment.Right,
                HudAnchor.Center => TextAlignment.Center,
                _ => TextAlignment.Left
            };
            var box = new Border
            {
                Tag = item.Id,
                Width = placement.Width, Height = placement.Height, ClipToBounds = true,
                Child = new TextBlock
                {
                    Text = item.Text, FontSize = Math.Max(1, placement.FontSize), Foreground = new SolidColorBrush(Color.Parse(item.Color)),
                    TextAlignment = alignment, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false
                }
            };
            SetLeft(box, placement.X);
            SetTop(box, placement.Y);
            Children.Add(box);
        }
    }
}
