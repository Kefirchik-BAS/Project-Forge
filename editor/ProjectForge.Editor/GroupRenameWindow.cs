using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Live bounded preview of an exact selection; returns only an explicit, revalidated operation.</summary>
internal sealed class GroupRenameWindow : Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly HashSet<Guid> _selected;
    private readonly ComboBox _mode = new() { Name = "GroupRenameMode" };
    private readonly TextBox _prefix = new() { Name = "GroupRenamePrefix", MaxLength = GroupRenamePlan.MaximumNameLength };
    private readonly TextBox _suffix = new() { Name = "GroupRenameSuffix", MaxLength = GroupRenamePlan.MaximumNameLength };
    private readonly TextBox _find = new() { Name = "GroupRenameFind", MaxLength = GroupRenamePlan.MaximumNameLength };
    private readonly TextBox _replace = new() { Name = "GroupRenameReplace", MaxLength = GroupRenamePlan.MaximumNameLength };
    private readonly TextBox _numberPrefix = new() { Name = "GroupRenameNumberPrefix", MaxLength = GroupRenamePlan.MaximumNameLength };
    private readonly TextBox _numberStart = new() { Name = "GroupRenameStart", MaxLength = 6, Text = "1" };
    private readonly TextBox _padding = new() { Name = "GroupRenamePadding", MaxLength = 1, Text = "2" };
    private readonly StackPanel _affixes = new() { Spacing = 6 };
    private readonly StackPanel _replacement = new() { Spacing = 6 };
    private readonly StackPanel _number = new() { Spacing = 6 };
    private readonly ListBox _rows = new() { Name = "GroupRenameRows" };
    private readonly TextBlock _count = new() { Name = "GroupRenameCount", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _error = new() { Name = "GroupRenameError", Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _apply = new() { Name = "GroupRenameApply", IsEnabled = false };
    private static string T(string key) => EditorLocalization.Get(key);
    private sealed record ModeChoice(GroupRenameMode Mode, string Label) { public override string ToString() => Label; }

    internal GroupRenameWindow(ForgeSceneManifest scene, IEnumerable<Guid> selected)
    {
        _scene = scene; _selected = selected.ToHashSet();
        Title = T("GroupRenameTitle"); Width = 740; Height = 595; MinWidth = 540; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new TextBlock { Text = T("GroupRenameHelp"), TextWrapping = TextWrapping.Wrap });
        _mode.ItemsSource = new[] { new ModeChoice(GroupRenameMode.Affixes, T("GroupRenameAffixes")),
            new ModeChoice(GroupRenameMode.Replace, T("GroupRenameLiteral")), new ModeChoice(GroupRenameMode.Number, T("GroupRenameNumber")) };
        _mode.SelectedIndex = 0;
        intro.Children.Add(_mode);
        _affixes.Children.Add(Field("GroupRenamePrefixLabel", _prefix));
        _affixes.Children.Add(Field("GroupRenameSuffixLabel", _suffix));
        _replacement.Children.Add(Field("GroupRenameFindLabel", _find));
        _replacement.Children.Add(Field("GroupRenameReplaceLabel", _replace));
        _number.Children.Add(Field("GroupRenameNumberPrefixLabel", _numberPrefix));
        _number.Children.Add(Field("GroupRenameStartLabel", _numberStart));
        _number.Children.Add(Field("GroupRenamePaddingLabel", _padding));
        intro.Children.Add(_affixes); intro.Children.Add(_replacement); intro.Children.Add(_number);
        intro.Children.Add(_count); intro.Children.Add(_error); body.Children.Add(intro);
        _rows.ItemTemplate = new FuncDataTemplate<GroupRenameRow>((row, _) =>
        {
            if (row is null) return new TextBlock();
            string Short(string value) => value.Length > 256 ? value[..256] + "…" : value;
            var panel = new StackPanel { Spacing = 2 };
            panel.Children.Add(new TextBlock { Text = Short(row.Before) + " → " + Short(row.After),
                TextWrapping = TextWrapping.Wrap, Foreground = row.Error is null ? Brushes.White : Brushes.Gold });
            panel.Children.Add(new TextBlock { Text = row.Id.ToString("D") + (row.Error is null ? "" : " · " + T(row.Error)),
                FontSize = 11, Opacity = 0.85, TextWrapping = TextWrapping.Wrap });
            return panel;
        });
        Grid.SetRow(_rows, 1); body.Children.Add(_rows);
        _apply.Content = T("GroupRenameApplyLabel");
        var cancel = new Button { Name = "GroupRenameCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _apply } };
        Grid.SetRow(buttons, 2); body.Children.Add(buttons); Content = body;
        _apply.Click += (_, _) =>
        {
            // Read the current control values; a delayed TextChanged event cannot authorize stale input.
            var request = CurrentRequest();
            if (GroupRenamePlan.Review(_scene, _selected, request).CanApply) Close(request);
            else Refresh();
        };
        _mode.SelectionChanged += (_, _) => Refresh();
        foreach (var input in new[] { _prefix, _suffix, _find, _replace, _numberPrefix, _numberStart, _padding })
            input.TextChanged += (_, _) => Refresh();
        Opened += (_, _) => _prefix.Focus();
        Refresh();
    }

    /// <summary>Use the visible label as the accessible name and keep inputs readable in narrow windows.</summary>
    private static Grid Field(string key, TextBox input)
    {
        string label = T(key);
        Avalonia.Automation.AutomationProperties.SetName(input, label);
        var row = new Grid { ColumnDefinitions = new("175,*"), ColumnSpacing = 8 };
        row.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(input, 1); row.Children.Add(input); return row;
    }

    /// <summary>Capture the active mode's raw fields independently; mode changes do not discard other drafts.</summary>
    private GroupRenameRequest CurrentRequest() => (_mode.SelectedItem as ModeChoice)?.Mode switch
    {
        GroupRenameMode.Replace => new(GroupRenameMode.Replace, _find.Text ?? "", _replace.Text ?? "", "", ""),
        GroupRenameMode.Number => new(GroupRenameMode.Number, _numberPrefix.Text ?? "", "", _numberStart.Text ?? "", _padding.Text ?? ""),
        _ => new(GroupRenameMode.Affixes, _prefix.Text ?? "", _suffix.Text ?? "", "", "")
    };

    /// <summary>Regenerate the complete ordered review without modifying scene or history.</summary>
    private void Refresh()
    {
        var request = CurrentRequest();
        _affixes.IsVisible = request.Mode == GroupRenameMode.Affixes;
        _replacement.IsVisible = request.Mode == GroupRenameMode.Replace;
        _number.IsVisible = request.Mode == GroupRenameMode.Number;
        var review = GroupRenamePlan.Review(_scene, _selected, request);
        _rows.ItemsSource = review.Rows;
        _count.Text = EditorLocalization.Format("GroupRenameCountLabel", _selected.Count, review.Rows.Count(row => row.Changed && row.Error is null));
        _error.Text = review.Error is null ? "" : T(review.Error);
        _apply.IsEnabled = review.CanApply;
    }
}
