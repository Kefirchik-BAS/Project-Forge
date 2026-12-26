using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A root destination is distinct from a cancelled dialog.</summary>
internal sealed record HierarchyParentChoice(Guid? ParentId, string Label, bool Changes)
{
    public override string ToString() => Label;
}

/// <summary>Explicit destination selector for an organized hierarchy, not a local-pose editor.</summary>
internal sealed class HierarchyParentWindow : Window
{
    /// <summary>Show the moved roots and eligible parent choices, including the world/root level.</summary>
    internal HierarchyParentWindow(ForgeSceneEntity[] roots, SceneHierarchyRow[] eligible)
    {
        Title = EditorLocalization.Get("HierarchyParentTitle"); Width = 680; Height = 470;
        MinWidth = 460; MinHeight = 330; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(18), RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 9 };
        var intro = new StackPanel { Spacing = 5 };
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("HierarchyParentSummary", roots.Length,
            string.Join(", ", roots.Take(8).Select(entity => entity.Name)) + (roots.Length > 8 ? "…" : "")),
            Name = "HierarchyParentSummary", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Get("HierarchyParentHelp"), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(intro);
        var search = new TextBox { Name = "HierarchyParentSearch", PlaceholderText = EditorLocalization.Get("HierarchyParentSearch") };
        Grid.SetRow(search, 1); grid.Children.Add(search);
        var choices = new[] { new HierarchyParentChoice(null, EditorLocalization.Get("HierarchyRoot"), roots.Any(entity => entity.ParentId.HasValue)) }
            .Concat(eligible.Select(row => new HierarchyParentChoice(row.Entity.Id,
                new string(' ', Math.Min(row.Depth, 10) * 2) + row.Entity.ToString() + " · " + row.Entity.Id.ToString("D"),
                roots.Any(entity => entity.ParentId != row.Entity.Id)))).ToArray();
        var list = new ListBox { Name = "HierarchyParentChoices", ItemsSource = choices, SelectedIndex = -1 };
        Grid.SetRow(list, 2); grid.Children.Add(list);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var apply = new Button { Name = "HierarchyParentApply", Content = EditorLocalization.Get("HierarchyParentApply"), IsEnabled = false };
        var cancel = new Button { Name = "HierarchyParentCancel", Content = EditorLocalization.Get("Cancel"), IsDefault = true, IsCancel = true };
        list.SelectionChanged += (_, _) => apply.IsEnabled = list.SelectedItem is HierarchyParentChoice { Changes: true };
        search.TextChanged += (_, _) =>
        {
            string query = search.Text?.Trim() ?? "";
            var previous = list.SelectedItem as HierarchyParentChoice;
            var filtered = choices.Where(choice => choice.ParentId is null || choice.Label.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource = filtered;
            list.SelectedItem = filtered.Contains(previous) ? previous : null;
            apply.IsEnabled = list.SelectedItem is HierarchyParentChoice { Changes: true };
        };
        apply.Click += (_, _) => { if (list.SelectedItem is HierarchyParentChoice { Changes: true } choice) Close(choice); };
        cancel.Click += (_, _) => Close(null);
        foreach (var button in new[] { apply, cancel }) { button.Margin = new Thickness(4); actions.Children.Add(button); }
        Grid.SetRow(actions, 3); grid.Children.Add(actions); Content = grid;
    }
}
