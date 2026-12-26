using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Checkbox preview for local groups, with deliberate opt-in and no file writes.</summary>
internal sealed class PrefabOverrideResetWindow : Window
{
    /// <summary>Display changed components and the source identity; nothing is selected by default.</summary>
    internal PrefabOverrideResetWindow(PrefabOverrideResetPlan plan)
    {
        Title = EditorLocalization.Get("PrefabResetTitle");
        Width = 660; Height = 470; MinWidth = 460; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(18), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        var header = new StackPanel { Spacing = 6 };
        header.Children.Add(new TextBlock { Text = EditorLocalization.Format("PrefabResetIdentity", plan.Entity.Name, plan.Source.Name),
            FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        header.Children.Add(new SelectableTextBlock { Text = plan.Source.PrefabId.ToString("D"), FontSize = 11 });
        header.Children.Add(new TextBlock { Text = EditorLocalization.Get("PrefabResetHelp"), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(header);
        var body = new StackPanel { Spacing = 9 };
        var checks = new Dictionary<string, CheckBox>(StringComparer.Ordinal);
        foreach (var group in plan.Groups)
        {
            var panel = new StackPanel { Spacing = 3 };
            var box = new CheckBox { Content = EditorLocalization.Get("PrefabGroup_" + group.Key),
                Name = "PrefabReset_" + group.Key, IsChecked = false };
            checks.Add(group.Key, box); panel.Children.Add(box);
            var details = new List<string>();
            foreach (var type in group.Added) details.Add(EditorLocalization.Format("ReplacePrefabComponentAdded", type));
            foreach (var type in group.Removed) details.Add(EditorLocalization.Format("ReplacePrefabComponentRemoved", type));
            foreach (var type in group.Changed) details.Add(EditorLocalization.Format("ReplacePrefabComponentChanged", type));
            if (group.ValuesMatch) details.Add(EditorLocalization.Get("PrefabResetValuesMatch"));
            panel.Children.Add(new SelectableTextBlock { Text = string.Join("\n", details),
                Name = "PrefabResetDetails_" + group.Key, FontSize = 11, Margin = new Thickness(24, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
            body.Children.Add(panel);
        }
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var all = new Button { Content = EditorLocalization.Get("PrefabResetSelectAll"), Name = "PrefabResetSelectAll" };
        var apply = new Button { Content = EditorLocalization.Get("PrefabResetApply"), Name = "PrefabResetApply", IsEnabled = false };
        var cancel = new Button { Content = EditorLocalization.Get("Cancel"), Name = "PrefabResetCancel", IsDefault = true, IsCancel = true };
        foreach (var check in checks.Values) check.IsCheckedChanged += (_, _) => apply.IsEnabled = checks.Values.Any(box => box.IsChecked == true);
        all.Click += (_, _) => { foreach (var check in checks.Values) check.IsChecked = true; };
        apply.Click += (_, _) => Close(checks.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToArray());
        cancel.Click += (_, _) => Close(null);
        foreach (var action in new[] { all, apply, cancel }) { action.Margin = new Thickness(4); actions.Children.Add(action); }
        Grid.SetRow(actions, 2); grid.Children.Add(actions); Content = grid;
    }
}
