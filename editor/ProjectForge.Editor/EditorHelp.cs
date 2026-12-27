using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

/// <summary>Contextual help for the editor's visible sections.</summary>
internal static class EditorHelp
{
    internal static readonly string[] Topics = ["GettingStartedCreate", "GettingStartedPlay", "GettingStartedEdit", "GettingStartedLogic", "GettingStartedExport", "HeadingInspector", "HeadingObject", "HeadingTransform", "HeadingSpriteAssets",
        "SpritePresentationHeading", "DecorHeading", "PlayerHeading", "CameraHeading", "ColliderHeader", "LightHeading",
        "ParticleHeading", "HeadingAnimation", "HeadingSettings", "MechanicsTitle", "GraphEditor", "CodeTitle"];

    /// <summary>Find the closest documented section, including controls nested in a collapsed section.</summary>
    internal static string Topic(Control control) =>
        control.Tag is string tag && Topics.Contains(tag) ? tag :
        control.GetLogicalAncestors().OfType<Expander>().Select(e => e.Tag as string)
            .FirstOrDefault(t => t is not null && Topics.Contains(t)) ?? "HeadingInspector";

    /// <summary>Show a searchable reference with keyboard-accessible topic selection.</summary>
    internal static Window Create(string? initial)
    {
        var window = new Window { Title = EditorLocalization.Get("HelpTitle"), Width = 740, Height = 490,
            MinWidth = 480, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var grid = new Grid { Margin = new Thickness(14), ColumnDefinitions = new ColumnDefinitions("220,*"), ColumnSpacing = 14 };
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        var search = new TextBox { Name = "EditorHelpSearch", PlaceholderText = EditorLocalization.Get("HelpSearch") };
        var list = new ListBox { Name = "EditorHelpTopics" };
        left.Children.Add(search); Grid.SetRow(list, 1); left.Children.Add(list); grid.Children.Add(left);
        var title = new TextBlock { Name = "EditorHelpTopicTitle", FontSize = 21, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var description = new TextBlock { Name = "EditorHelpDescription", TextWrapping = TextWrapping.Wrap, LineHeight = 23 };
        var right = new StackPanel { Spacing = 12 }; right.Children.Add(title); right.Children.Add(description);
        var scroll = new ScrollViewer { Content = right }; Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        void Filter()
        {
            string query = search.Text?.Trim() ?? "";
            var topics = Topics.Where(t => EditorLocalization.Get(t).Contains(query, StringComparison.OrdinalIgnoreCase) ||
                EditorLocalization.Get("Help" + t).Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource = topics;
            list.SelectedIndex = topics.Length == 0 ? -1 : Math.Max(0, Array.IndexOf(topics, initial ?? ""));
            RefreshTopic();
        }
        void RefreshTopic()
        {
            if (list.SelectedItem is not string key)
            {
                title.Text = EditorLocalization.Get("HelpNoResults");
                description.Text = "";
                return;
            }
            title.Text = EditorLocalization.Get(key);
            description.Text = EditorLocalization.Get("Help" + key);
        }
        list.SelectionChanged += (_, _) => RefreshTopic();
        // Present localized titles while retaining stable topic identifiers.
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((key, _) =>
            new TextBlock { Text = key is null ? "" : EditorLocalization.Get(key), TextWrapping = TextWrapping.Wrap });
        search.TextChanged += (_, _) => { initial = null; Filter(); };
        Filter(); window.Content = grid; return window;
    }
}

public partial class MainWindow
{
    private readonly HashSet<Control> _automaticHints = [];

    /// <summary>Add short hints to inspector controls that have no authored tooltip.</summary>
    private void RefreshInspectorHints()
    {
        foreach (var control in InspectorScrollViewer.GetLogicalDescendants().OfType<Control>())
        {
            if (control is not (Button or TextBox or ComboBox or CheckBox) || control.Tag is string) continue;
            if (!_automaticHints.Contains(control) && ToolTip.GetTip(control) is not null) continue;
            string topic = EditorHelp.Topic(control);
            string label = control is Button { Content: string text } ? text + " · " : "";
            ToolTip.SetTip(control, label + EditorLocalization.Get("Help" + topic));
            _automaticHints.Add(control);
        }
    }

    private readonly HashSet<Control> _editorHints = [];

    /// <summary>Supply localized hints for editor controls without a dedicated help message.</summary>
    private void RefreshEditorHints()
    {
        foreach (var control in this.GetLogicalDescendants().OfType<Control>())
        {
            if (control is not (Button or TextBox or ComboBox or CheckBox or Slider)) continue;
            if (!_editorHints.Contains(control) && ToolTip.GetTip(control) is not null) continue;
            string? label = control switch
            {
                Button { Content: string value } => value,
                TextBox box => box.PlaceholderText,
                _ => null
            };
            label ??= Avalonia.Automation.AutomationProperties.GetName(control);
            if (string.IsNullOrWhiteSpace(label)) continue;
            ToolTip.SetTip(control, EditorLocalization.Format("HintControl", label));
            _editorHints.Add(control);
        }
    }

    /// <summary>Open the read-only local first-project guide without changing the launcher or scene.</summary>
    private async void OnFirstProjectHelpClick(object? sender, RoutedEventArgs args)
    {
        await EditorHelp.Create("GettingStartedCreate").ShowDialog(this);
    }

    /// <summary>Open the reference at the selected inspector section.</summary>
    private async void OnInspectorHelpClick(object? sender, RoutedEventArgs args)
    {
        string? topic = (sender as Control)?.Tag as string;
        await EditorHelp.Create(topic).ShowDialog(this);
    }
}
