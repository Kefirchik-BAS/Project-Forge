using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly Dictionary<Guid, Border> _regionVisuals = new();
    private static readonly string[] RegionHex = ["5894D6", "3CB5AE", "D5AC50", "AC83D9", "D67C99", "72BC7B"];
    private static Color RegionColor(string value) => Color.Parse("#" + RegionHex[Array.IndexOf(GraphCommentRegions.Colors, value)]);

    /// <summary>Follow actual current card bounds even during a drag or resize; annotations cannot intercept input.</summary>
    private void RefreshCommentRegionVisuals()
    {
        var regions = _draft.CommentRegions();
        if (regions is null || regions.Length == 0) return;
        foreach (var region in regions)
        {
            double left = double.PositiveInfinity, top = double.PositiveInfinity, right = double.NegativeInfinity, bottom = double.NegativeInfinity;
            foreach (var id in region.Nodes)
            {
                if (!_cards.TryGetValue(id, out var card)) continue;
                double x = Canvas.GetLeft(card), y = Canvas.GetTop(card);
                left = Math.Min(left, x); top = Math.Min(top, y); right = Math.Max(right, x + card.Width); bottom = Math.Max(bottom, y + card.Height);
            }
            if (!double.IsFinite(left)) continue;
            if (!_regionVisuals.TryGetValue(region.Id, out var visual))
            {
                var color = RegionColor(region.Color);
                visual = new Border { Name = "GraphCommentRegion", Tag = region.Id, ZIndex = -1, IsHitTestVisible = false,
                    Background = new SolidColorBrush(Color.FromArgb(25, color.R, color.G, color.B)),
                    BorderBrush = new SolidColorBrush(color), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
                    Child = new TextBlock { Text = region.Title, Foreground = new SolidColorBrush(color), FontWeight = FontWeight.SemiBold,
                        Margin = new Thickness(8, 3, 8, 0), VerticalAlignment = VerticalAlignment.Top, TextTrimming = TextTrimming.CharacterEllipsis } };
                _regionVisuals.Add(region.Id, visual); _canvas.Children.Add(visual);
            }
            double x0 = Math.Max(0, left - 12), y0 = Math.Max(0, top - 28);
            Canvas.SetLeft(visual, x0); Canvas.SetTop(visual, y0);
            visual.Width = right + 12 - x0; visual.Height = bottom + 12 - y0;
        }
    }

    private sealed record RegionRow(GraphCommentRegion Region, string Caption) { public override string ToString() => Caption; }
    private sealed record RegionAction(string Kind, Guid? Id, string Title, string Color, Guid[] Members);

    /// <summary>Explicitly manage named regions or select their live member nodes; cancel is always non-mutating.</summary>
    private async Task ShowCommentRegionsAsync()
    {
        if (_draft.CommentRegions() is not { } regions) { _status.Text = T("GraphRegionInvalid"); return; }
        var snapshot = _draft.Document;
        Guid[] selected = (_groupNodes.Count > 1 ? _groupNodes.ToArray() : _selected is Guid id ? new[] { id } : [])
            .Where(id => _cards.ContainsKey(id)).Distinct().Order().ToArray();
        var dialog = new Window { Title = T("GraphRegions"), Width = 540, Height = 470, MinWidth = 430, MinHeight = 390,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var panel = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        var rows = regions.Select(region => new RegionRow(region, region.Title + " · " + region.Nodes.Count(id => _cards.ContainsKey(id)) + "/" + region.Nodes.Length)).ToArray();
        var list = new ListBox { Name = "GraphRegionList", ItemsSource = rows, Height = 125 };
        var title = new TextBox { Name = "GraphRegionTitle", MaxLength = 80, PlaceholderText = T("GraphRegionTitle") };
        var color = new ComboBox { Name = "GraphRegionColor", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = GraphCommentRegions.Colors, SelectedIndex = 0,
            ItemTemplate = new FuncDataTemplate<string>((c, _) => c is null ? new TextBlock() :
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new Border { Width = 18, Height = 18,
                    Background = new SolidColorBrush(RegionColor(c)), CornerRadius = new CornerRadius(3) }, new TextBlock { Text = T("GraphRegionColor_" + c) } } }) };
        var hint = new TextBlock { Text = EditorLocalization.Format("GraphRegionSelection", selected.Length), TextWrapping = TextWrapping.Wrap };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Salmon };
        RegionRow? current = null;
        var create = MakeButton("GraphRegionCreate", () => Accept("create")); create.Name = "GraphRegionCreate";
        var update = MakeButton("GraphRegionUpdate", () => Accept("update")); update.Name = "GraphRegionUpdate";
        var select = MakeButton("GraphRegionSelect", () => Accept("select")); select.Name = "GraphRegionSelect";
        var frame = MakeButton("GraphRegionFrame", () => Accept("frame")); frame.Name = "GraphRegionFrame";
        var remove = MakeButton("GraphRegionRemove", () => Accept("remove")); remove.Name = "GraphRegionRemove";
        var cancel = MakeButton("Cancel", () => dialog.Close());
        void RefreshActions()
        {
            create.IsEnabled = selected.Length is >= 1 and <= GraphCommentRegions.MaximumMembers && regions.Length < GraphCommentRegions.Maximum;
            update.IsEnabled = current is not null && current.Region.Nodes.Any(id => _cards.ContainsKey(id));
            select.IsEnabled = frame.IsEnabled = update.IsEnabled; remove.IsEnabled = current is not null;
        }
        void Accept(string kind)
        {
            Guid[] members = kind == "create" ? selected : current?.Region.Nodes.Where(id => _cards.ContainsKey(id)).ToArray() ?? [];
            string name = title.Text?.Trim() ?? "";
            if (kind is "create" or "update" && (!GraphCommentRegions.ValidTitle(name) || color.SelectedIndex < 0 || members.Length == 0))
            { error.Text = T("GraphRegionInvalid"); return; }
            dialog.Close(new RegionAction(kind, kind == "create" ? null : current?.Region.Id, name,
                GraphCommentRegions.Colors[Math.Max(0, color.SelectedIndex)], members));
        }
        list.SelectionChanged += (_, _) =>
        {
            current = list.SelectedItem as RegionRow;
            if (current is not null) { title.Text = current.Region.Title; color.SelectedIndex = Array.IndexOf(GraphCommentRegions.Colors, current.Region.Color); }
            RefreshActions();
        };
        panel.Children.Add(new TextBlock { Text = T("GraphRegionsHelp"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(list); panel.Children.Add(hint); panel.Children.Add(title); panel.Children.Add(color); panel.Children.Add(error);
        var actions = new WrapPanel(); foreach (var button in new[] { create, update, select, frame, remove, cancel }) actions.Children.Add(button);
        panel.Children.Add(actions); dialog.Content = new ScrollViewer { Content = panel };
        RefreshActions();
        if (await dialog.ShowDialog<RegionAction?>(this) is not { } action) return;
        if (!ReferenceEquals(snapshot, _draft.Document)) { _status.Text = T("GraphRegionInvalid"); return; }
        TryEdit(() =>
        {
            if (action.Kind is "select" or "frame")
            {
                _groupNodes.Clear(); _groupNodes.UnionWith(action.Members); _selected = action.Members.FirstOrDefault(); _armed = null;
                RefreshSelection(); RefreshInspector();
                if (action.Kind == "frame") FrameSelectedNodes();
                return;
            }
            if (action.Kind == "remove" && action.Id is Guid target) _draft.RemoveCommentRegion(target);
            else if (action.Kind is "create" or "update") _draft.SetCommentRegion(action.Id, action.Title, action.Color, action.Members);
            Refresh();
        });
    }
}
