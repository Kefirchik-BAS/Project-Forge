using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Draws the authoring footprint, independent of sprite scale; nearby dots are entity origins, not solver hits.</summary>
    private void RenderAreaGeometry(Canvas canvas, Guid? id, string? widthText, string? heightText)
    {
        canvas.Children.Clear();
        var entity = _scene.Entities.FirstOrDefault(e => e.Id == id && e.Enabled);
        if (entity is null || !int.TryParse(widthText, out int hw) || !int.TryParse(heightText, out int hh) ||
            !GraphNodeTypes.ValidAreaExtents(hw, hh)) return;
        var pose = ForgeSceneTransform2D.Read(entity);
        double angle = (pose.RotationDegrees % 360) * Math.PI / 180;
        double c = Math.Cos(angle), s = Math.Sin(angle);
        Point Rotate(double x, double y) => new(x * c - y * s, x * s + y * c);
        double extX = Math.Abs(c) * hw + Math.Abs(s) * hh;
        double extY = Math.Abs(s) * hw + Math.Abs(c) * hh;
        double scale = Math.Min((canvas.Width - 24) / (2 * extX), (canvas.Height - 24) / (2 * extY));
        if (!double.IsFinite(scale) || scale <= 0) return;
        Point Plot(double x, double y) => new(canvas.Width / 2 + x * scale, canvas.Height / 2 + y * scale);
        var corners = new[] { Rotate(-hw,-hh), Rotate(hw,-hh), Rotate(hw,hh), Rotate(-hw,hh) };
        canvas.Children.Add(new Polygon { Name = "AreaFootprint", Points = corners.Select(p => Plot(p.X,p.Y)).ToList(),
            Stroke = new SolidColorBrush(Color.Parse("#51EFD1")), StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(45,81,239,209)) });
        foreach (var other in _scene.Entities.Where(e => e.Enabled && e.Id != id))
        {
            var p = ForgeSceneTransform2D.Read(other);
            Point point = Plot(p.PositionX - pose.PositionX, p.PositionY - pose.PositionY);
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point.X < 3 || point.X > canvas.Width - 3 ||
                point.Y < 3 || point.Y > canvas.Height - 3) continue;
            AddDot(point, Brushes.LightGray, 5);
        }
        AddDot(Plot(0,0), Brushes.Gold, 7);

        /// <summary>Place an origin marker without making the preview interactive.</summary>
        void AddDot(Point p, IBrush brush, double size)
        {
            var dot = new Ellipse { Width = size, Height = size, Fill = brush };
            Canvas.SetLeft(dot,p.X-size/2); Canvas.SetTop(dot,p.Y-size/2); canvas.Children.Add(dot);
        }
    }
}
