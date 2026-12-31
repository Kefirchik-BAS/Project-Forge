using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private sealed record HudSizeRow(int AspectIndex, HudSizeIssue Issue, string Caption);

    /// <summary>Inspect all preview ratios with the same placement used by gameplay and jump to a specific warning.</summary>
    private async Task CheckHudSizesAsync()
    {
        if (_manipulation.GestureActive || !Apply()) return;
        var document = _draft;
        var items = Items.ToDictionary(item => item.Id);
        string[] labels = ["16:9", "4:3", "21:9", "9:16"];
        var rows = new List<HudSizeRow>();
        var summary = new UniformGrid { Rows = 1, Columns = 4 };
        for (int i = 1; i < HudAspectRatios.Length; i++)
        {
            string label = labels[i - 1];
            double height = HudLayout.ReferenceHeight;
            var issues = HudLayout.InspectSize(document, height * HudAspectRatios[i], height);
            summary.Children.Add(new Border
            {
                Margin = new Thickness(2), Padding = new Thickness(7),
                Background = Brush.Parse("#202A37"), CornerRadius = new CornerRadius(4),
                Child = new StackPanel { Spacing = 4, Children =
                {
                    new TextBlock { Text = label, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = string.Format(T("HudStudioSizeCount"), issues.Length),
                        Foreground = Brush.Parse(issues.Length == 0 ? "#9CDDB0" : "#FFC070") }
                }}
            });
            foreach (var issue in issues)
            {
                var item = items[issue.ElementId];
                string reason = string.Join(" · ", new[]
                {
                    issue.InsetsClamped ? T("HudStudioSizeClamp") : "",
                    issue.RotationClipped ? T("HudStudioSizeClip") : ""
                }.Where(value => value.Length != 0));
                string caption = item.Text.Replace('\r', ' ').Replace('\n', ' ');
                if (caption.Length > 60) caption = caption[..60] + "…";
                rows.Add(new(i, issue, label + " · " + caption + " · #" + item.Id.ToString("N")[..8] + "\n" + reason));
            }
        }

        var dialog = new Window
        {
            Name = "HudStudioSizeAudit", Title = T("HudStudioCheckSizes"), Width = 620, Height = 460,
            MinWidth = 480, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 8 };
        var hint = new TextBlock { Text = T("HudStudioCheckSizesHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        grid.Children.Add(hint); Grid.SetRow(summary, 1); grid.Children.Add(summary);
        var list = new ListBox { Name = "HudStudioSizeIssues", ItemsSource = rows.Select(row => row.Caption).ToArray(),
            IsVisible = rows.Count != 0 };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((caption, _) =>
            new TextBlock { Text = caption, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4) });
        Grid.SetRow(list, 2); grid.Children.Add(list);
        var clear = new TextBlock { Name = "HudStudioSizeClear", Text = T("HudStudioSizeClear"),
            TextWrapping = TextWrapping.Wrap, IsVisible = rows.Count == 0, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brush.Parse("#9CDDB0") };
        Grid.SetRow(clear, 2); grid.Children.Add(clear);
        var open = Button("HudStudioSizeOpen", () =>
        {
            int index = list.SelectedIndex;
            if (index >= 0 && index < rows.Count) dialog.Close(rows[index]);
        });
        open.Name = "HudStudioSizeOpen"; open.Classes.Add("primary");
        open.IsEnabled = false;
        list.SelectionChanged += (_, _) => open.IsEnabled = list.SelectedIndex >= 0;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { open, Button("HelpClose", () => dialog.Close(null)) } };
        Grid.SetRow(actions, 3); grid.Children.Add(actions);
        dialog.Content = grid;
        if (await dialog.ShowDialog<HudSizeRow?>(this) is not { } chosen || !ReferenceEquals(_draft, document) ||
            _manipulation.GestureActive) return;
        int target = Array.FindIndex(Items, item => item.Id == chosen.Issue.ElementId);
        if (target < 0) return;
        _hudAspect.SelectedIndex = chosen.AspectIndex;
        _list.SelectedIndex = target;
        _list.ScrollIntoView(target);
    }
}
