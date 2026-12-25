using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Provides eight one-based mask toggles synchronized with the existing numeric draft; invalid text remains editable.</summary>
    private static Control CreateLayerMaskPicker(TextBox numeric)
    {
        var panel = new StackPanel { Spacing = 3 };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        var flags = Enumerable.Range(1,8).Select(layer => new CheckBox
        {
            Name = "QueryMaskBit" + layer, Content = layer.ToString(), MinWidth = 48
        }).ToArray();
        foreach (var flag in flags) row.Children.Add(flag);
        panel.Children.Add(Label(T("GraphMaskToggleHint")));
        panel.Children.Add(row);
        bool synchronizing = false;
        /// <summary>Reflects valid numeric text without rewriting it or causing another draft edit.</summary>
        void Reflect()
        {
            synchronizing = true;
            try
            {
                bool valid = int.TryParse(numeric.Text, out int mask) && mask is >= 0 and <= 255;
                for (int i = 0; i < flags.Length; i++)
                {
                    flags[i].IsEnabled = valid;
                    flags[i].IsChecked = valid && (mask & (1 << i)) != 0;
                }
            }
            finally { synchronizing = false; }
        }
        foreach (var flag in flags)
        {
            flag.PropertyChanged += (_, e) =>
            {
                if (e.Property != ToggleButton.IsCheckedProperty || synchronizing || !flag.IsEnabled) return;
                int mask = 0;
                for (int i = 0; i < flags.Length; i++)
                    if (flags[i].IsChecked == true) mask |= 1 << i;
                numeric.Text = mask.ToString();
            };
        }
        numeric.TextChanged += (_, _) => Reflect();
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        var all = new Button { Content = T("GraphMaskAll"), Name = "QueryMaskAll", Margin = new Thickness(0,0,5,0) };
        var none = new Button { Content = T("GraphMaskNone"), Name = "QueryMaskNone" };
        all.Click += (_, _) => numeric.Text = "255";
        none.Click += (_, _) => numeric.Text = "0";
        buttons.Children.Add(all); buttons.Children.Add(none); panel.Children.Add(buttons);
        Reflect();
        return panel;
    }

    /// <summary>Draws the finite authoring segment; no runtime intersection or visibility is inferred.</summary>
    private void RenderSegmentGeometry(Canvas canvas, Guid? startId, Guid? endId)
    {
        canvas.Children.Clear();
        var start = _scene.Entities.FirstOrDefault(e => e.Enabled && e.Id == startId);
        var end = _scene.Entities.FirstOrDefault(e => e.Enabled && e.Id == endId);
        if (start is null || end is null || start.Id == end.Id) return;
        var a = ForgeSceneTransform2D.Read(start);
        var b = ForgeSceneTransform2D.Read(end);
        double dx = b.PositionX - a.PositionX, dy = b.PositionY - a.PositionY;
        if (!double.IsFinite(dx) || !double.IsFinite(dy)) return;
        double scale = Math.Min((canvas.Width - 24) / Math.Max(1, Math.Abs(dx)),
            (canvas.Height - 24) / Math.Max(1, Math.Abs(dy)));
        Point Plot(double x, double y) => new(canvas.Width / 2 + (x - dx/2) * scale, canvas.Height / 2 + (y - dy/2) * scale);
        var first = Plot(0,0); var last = Plot(dx,dy);
        canvas.Children.Add(new Line { Name = "SegmentFootprint", StartPoint = first, EndPoint = last,
            Stroke = new SolidColorBrush(Color.Parse("#51EFD1")), StrokeThickness = 2 });
        foreach (var entity in _scene.Entities.Where(e => e.Enabled && e.Id != start.Id && e.Id != end.Id))
        {
            var pose = ForgeSceneTransform2D.Read(entity);
            var point = Plot(pose.PositionX - a.PositionX, pose.PositionY - a.PositionY);
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || point.X < 3 || point.X > canvas.Width - 3 ||
                point.Y < 3 || point.Y > canvas.Height - 3) continue;
            AddPoint(point, Brushes.LightGray, 5);
        }
        AddPoint(first, Brushes.Gold, 9);
        AddPoint(last, new SolidColorBrush(Color.Parse("#51EFD1")), 5);
        /// <summary>Shows an origin point, with different sizes for coincident endpoints.</summary>
        void AddPoint(Point p, IBrush brush, double size)
        {
            var dot = new Ellipse { Width = size, Height = size, Fill = brush };
            Canvas.SetLeft(dot,p.X-size/2); Canvas.SetTop(dot,p.Y-size/2); canvas.Children.Add(dot);
        }
    }
}
