using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>One quiet, bordered surface for the command bars, rule filters and shared inspector.</summary>
    private static Border StudioSurface(Control child) => new()
    {
        Child = child, Background = Brush.Parse("#232A35"), BorderBrush = Brush.Parse("#353F4E"),
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6,4)
    };

    /// <summary>The two views are always visible in a single mode selector; they share the same authored draft.</summary>
    private Control BuildStudioModeBar()
    {
        _graphToggle.Content = T("GraphStudioGraph");
        _rulesToggle.Content = T("RuleView");
        foreach (var toggle in new[] { _graphToggle, _rulesToggle })
        {
            toggle.Classes.Add("studio-mode");
            toggle.Padding = new Thickness(12,5);
            toggle.MinWidth = 76;
        }
        ToolTip.SetTip(_graphToggle, T("RuleOpenGraph"));
        ToolTip.SetTip(_rulesToggle, T("RuleViewHelp"));
        _graphToggle.IsChecked = true;
        _graphToggle.Click += (_, _) => ShowRules(false);
        _rulesToggle.Click += (_, _) => ShowRules(_rulesToggle.IsChecked == true);
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3,
            Children = { _graphToggle, _rulesToggle } };
        var scene = Label(_scene.Name, true);
        scene.VerticalAlignment = VerticalAlignment.Center;
        scene.TextTrimming = TextTrimming.CharacterEllipsis;
        scene.TextWrapping = TextWrapping.NoWrap;
        var bar = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        bar.Children.Add(scene); Grid.SetColumn(modes, 1); bar.Children.Add(modes);
        return StudioSurface(bar);
    }
}
