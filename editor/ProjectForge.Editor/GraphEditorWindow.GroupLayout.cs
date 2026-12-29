using Avalonia;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Expose only group-local geometry actions; all card links, comments and values stay intact.</summary>
    private void BuildGroupLayoutTools()
    {
        string[] labels = ["Left", "CenterX", "Right", "Top", "CenterY", "Bottom", "EqualHorizontalGap", "EqualVerticalGap", "Row", "Column", "Grid"];
        var picker = new ComboBox
        {
            Name = "GraphGroupLayoutMode", ItemsSource = labels.Select(key => T("GraphGroupLayout" + key)).ToArray(),
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var settings = new StackPanel { Spacing = 4, IsVisible = false };
        var count = new TextBox { Name = "GraphGridColumns", MaxLength = 6,
            Text = Math.Ceiling(Math.Sqrt(_groupNodes.Count)).ToString() };
        var gap = new TextBox { Name = "GraphGridGap", MaxLength = 4, Text = "32" };
        var columnLabel = Label(T("GraphGridColumns"));
        var diagram = new Canvas { Width = 176, Height = 96, ClipToBounds = true,
            Background = new SolidColorBrush(Color.Parse("#191D27")) };
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11 };
        settings.Children.Add(columnLabel);
        settings.Children.Add(count);
        settings.Children.Add(Label(T("GraphGridGap")));
        settings.Children.Add(gap);
        settings.Children.Add(diagram);
        settings.Children.Add(hint);

        // Hidden controls never affect row or column placement.
        int Columns() => picker.SelectedIndex switch
        {
            8 => _groupNodes.Count, 9 => 1,
            _ => int.TryParse(count.Text, out int n) ? n : 0
        };
        int Gap() => int.TryParse(gap.Text, out int value) ? value : -1;
        var apply = MakeButton("GraphGroupLayoutApply", () => TryEdit(() =>
        {
            if (picker.SelectedIndex < 0) return;
            var sizes = _nodeLayouts.ToDictionary(row => row.Key, row => (row.Value.Width, row.Value.Height));
            bool packed = picker.SelectedIndex >= 8;
            bool changed = packed ? _draft.PackCards(_groupNodes, sizes, Columns(), Gap())
                : _draft.LayoutGroup(_groupNodes, sizes, (GraphGroupLayout)picker.SelectedIndex);
            if (!changed)
            {
                _status.Text = T("GraphAlreadyArranged");
                return;
            }
            _armed = null;
            Refresh();
            if (packed) FrameSelectedNodes();
            _status.Text = T("GraphGroupLayoutDone");
        }));
        apply.Name = "GraphGroupLayoutApply";
        // Render only the selected cards. Check actual rectangles against nearby unselected cards.
        void Preview()
        {
            int mode = picker.SelectedIndex;
            settings.IsVisible = mode >= 8;
            columnLabel.IsVisible = count.IsVisible = mode == 10;
            apply.IsEnabled = mode >= 0 && (mode is not (6 or 7) || _groupNodes.Count >= 3);
            if (mode < 8) return;
            diagram.Children.Clear();
            apply.IsEnabled = false;
            if (Columns() < 1 || Columns() > _groupNodes.Count || Gap() is < 0 or > 1024)
            {
                hint.Text = EditorLocalization.Format("GraphGridInvalid", _groupNodes.Count);
                return;
            }
            try
            {
                var sizes = _nodeLayouts.ToDictionary(row => row.Key, row => (row.Value.Width, row.Value.Height));
                var plan = _draft.PlanCardGrid(_groupNodes, sizes, Columns(), Gap());
                var cards = plan.Select(pair => new Rect(pair.Value.X, pair.Value.Y,
                    sizes[pair.Key].Width, sizes[pair.Key].Height)).ToArray();
                double left = cards.Min(r => r.Left), top = cards.Min(r => r.Top);
                double width = cards.Max(r => r.Right) - left, height = cards.Max(r => r.Bottom) - top;
                var area = new Rect(left, top, width, height);
                var nearby = _draft.Document.Nodes.Where(n => !plan.ContainsKey(n.Id) && sizes.ContainsKey(n.Id))
                    .Select(n => new Rect(n.Position.X, n.Position.Y, sizes[n.Id].Width, sizes[n.Id].Height))
                    .Where(r => area.Intersects(r)).ToArray();
                double scale = Math.Min(168 / width, 88 / height);
                int collisions = 0;
                foreach (var card in cards)
                {
                    bool hit = nearby.Any(other => card.Intersects(other));
                    if (hit) collisions++;
                    var mark = new Border { Background = hit ? Brushes.Salmon : Brushes.SteelBlue,
                        Width = Math.Max(1, card.Width * scale - 1), Height = Math.Max(1, card.Height * scale - 1) };
                    Canvas.SetLeft(mark, (176 - width * scale) / 2 + (card.X - left) * scale);
                    Canvas.SetTop(mark, (96 - height * scale) / 2 + (card.Y - top) * scale);
                    diagram.Children.Add(mark);
                }
                hint.Text = collisions > 0 ? EditorLocalization.Format("GraphGridOverlap", collisions)
                    : $"{Math.Ceiling(width)} × {Math.Ceiling(height)}";
                apply.IsEnabled = true;
            }
            catch (InvalidOperationException error) { hint.Text = error.Message; }
        }
        picker.SelectionChanged += (_, _) => Preview();
        count.TextChanged += (_, _) => Preview();
        gap.TextChanged += (_, _) => Preview();
        _inspector.Children.Add(Label(T("GraphGroupLayoutTitle"), true));
        _inspector.Children.Add(picker);
        _inspector.Children.Add(settings);
        _inspector.Children.Add(apply);
        _inspector.Children.Add(Label(T("GraphGroupLayoutHint")));
    }
}
