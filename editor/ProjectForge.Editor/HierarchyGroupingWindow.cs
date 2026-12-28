using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A compact preview of the new organizational parent and every selected branch root.</summary>
internal sealed class HierarchyGroupingWindow : Window
{
    internal HierarchyGroupingWindow(HierarchyGroupingPlan plan)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title = T("HierarchyGroupTitle"); Width = 620; Height = 455; MinWidth = 435; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new TextBlock { Text = T("HierarchyGroupHelp"), TextWrapping = TextWrapping.Wrap });
        var parent = plan.ParentId is Guid id ? plan.Entities.Single(entity => entity.Id == id) : null;
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("HierarchyGroupParent",
            parent is null ? T("HierarchyRoot") : parent.Name + " · " + parent.Id.ToString("D")),
            TextWrapping = TextWrapping.Wrap });
        var name = new TextBox { Name = "HierarchyGroupName", MaxLength = GroupRenamePlan.MaximumNameLength,
            Text = plan.DefaultName(T("HierarchyGroupDefaultName")), PlaceholderText = T("HierarchyGroupName") };
        Avalonia.Automation.AutomationProperties.SetName(name, T("HierarchyGroupName"));
        intro.Children.Add(new TextBlock { Text = T("HierarchyGroupName") });
        intro.Children.Add(name);
        var issue = new TextBlock { Name = "HierarchyGroupIssue", Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
        intro.Children.Add(issue);
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("HierarchyGroupCount", plan.Roots.Length) });
        body.Children.Add(intro);
        var rows = new ListBox { Name = "HierarchyGroupRoots", ItemsSource = plan.Roots };
        rows.ItemTemplate = new FuncDataTemplate<ForgeSceneEntity>((entity, _) =>
        {
            if (entity is null) return new TextBlock();
            return new StackPanel { Spacing = 2, Children = {
                new TextBlock { Text = entity.Name, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = entity.Id.ToString("D"), FontSize = 11, Opacity = 0.85 } } };
        });
        Grid.SetRow(rows, 1); body.Children.Add(rows);
        var apply = new Button { Name = "HierarchyGroupApply", Content = T("HierarchyGroupApply"), IsEnabled = false };
        var cancel = new Button { Name = "HierarchyGroupCancel", Content = T("Cancel"), IsCancel = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, apply } };
        Grid.SetRow(actions, 2); body.Children.Add(actions); Content = body;
        void Validate()
        {
            var error = plan.NameError(name.Text?.Trim() ?? "");
            apply.IsEnabled = error is null;
            issue.Text = error is null ? "" : T(error);
        }
        name.TextChanged += (_, _) => Validate();
        apply.Click += (_, _) =>
        {
            // Validate current raw field; delayed TextChanged must not authorize a previously valid name.
            var next = name.Text?.Trim() ?? "";
            if (plan.NameError(next) is null) Close(next); else Validate();
        };
        cancel.Click += (_, _) => Close();
        Opened += (_, _) => { name.Focus(); name.SelectAll(); };
        Validate();
    }
}
