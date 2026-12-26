using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only batch preview; all selected changes are confirmed together, or none are applied.</summary>
internal sealed class PrefabBatchRefreshWindow : Window
{
    internal PrefabBatchRefreshWindow(PrefabBatchRefreshPlan plan, int locked, int independent)
    {
        Title = EditorLocalization.Get("PrefabBatchTitle");
        Width = 720; Height = 490; MinWidth = 460; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(18), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        var summary = new StackPanel { Spacing = 6 };
        summary.Children.Add(new TextBlock { Name = "PrefabBatchSummary", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold,
            Text = EditorLocalization.Format("PrefabBatchSummary", plan.Rows.Length, plan.Changed,
                plan.Rows.Sum(row => row.Result.Updated), plan.Rows.Sum(row => row.Result.Overrides), locked, independent) });
        summary.Children.Add(new TextBlock { Text = EditorLocalization.Get("PrefabBatchHelp"), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(summary);
        var rows = new ListBox { Name = "PrefabBatchRows", ItemsSource = plan.Rows.Select(row =>
            EditorLocalization.Format("PrefabBatchRow", row.Before.Name, row.Before.Id.ToString("D"),
                row.Result.SourceName, row.Result.Updated, row.Result.Overrides,
                EditorLocalization.Get(row.Changed ? "PrefabBatchWillChange" : "PrefabBatchNoChange"))).ToArray() };
        Grid.SetRow(rows, 1); grid.Children.Add(rows);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var apply = new Button { Name = "PrefabBatchApply", Content = EditorLocalization.Get("PrefabBatchApply"), IsEnabled = plan.Changed > 0 };
        var cancel = new Button { Name = "PrefabBatchCancel", Content = EditorLocalization.Get("Cancel"), IsDefault = true, IsCancel = true };
        apply.Click += (_, _) => Close(true); cancel.Click += (_, _) => Close(false);
        foreach (var button in new[] { apply, cancel }) { button.Margin = new Thickness(4); actions.Children.Add(button); }
        Grid.SetRow(actions, 2); grid.Children.Add(actions); Content = grid;
    }
}
