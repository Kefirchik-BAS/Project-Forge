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
    private static readonly string[] FirstProject = ["GettingStartedCreate", "GettingStartedEdit", "GettingStartedPlay", "GettingStartedLogic", "GettingStartedExport"];
    private static readonly string[] OptionalCSharp = ["GettingStartedCSharpAssign", "GettingStartedCSharpRun"];
    internal static readonly string[] Topics = [..FirstProject, ..OptionalCSharp, "HeadingInspector", "HeadingObject", "HeadingTransform", "HeadingSpriteAssets",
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
        var grid = new Grid { Margin = new Thickness(12), ColumnDefinitions = new ColumnDefinitions("205,*"),
            RowDefinitions = new RowDefinitions("*,Auto"), ColumnSpacing = 12, RowSpacing = 10 };
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        var search = new TextBox { Name = "EditorHelpSearch", PlaceholderText = EditorLocalization.Get("HelpSearch") };
        var list = new ListBox { Name = "EditorHelpTopics" };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        left.Children.Add(search); Grid.SetRow(list, 1); left.Children.Add(list); grid.Children.Add(left);
        var title = new TextBlock { Name = "EditorHelpTopicTitle", FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var description = new SelectableTextBlock { Name = "EditorHelpDescription", TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        // Reserve a gutter so an overlay scrollbar cannot obscure the selectable instructions.
        var right = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 12, 0), Children = { title, description } };
        var scroll = new ScrollViewer { Name = "EditorHelpScroll", Content = right,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetColumn(scroll, 1); grid.Children.Add(scroll);
        var previous = new Button { Name = "EditorHelpPrevious", Content = EditorLocalization.Get("HelpPrevious") };
        var next = new Button { Name = "EditorHelpNext", Content = EditorLocalization.Get("HelpNext") };
        var close = new Button { Name = "EditorHelpClose", Content = EditorLocalization.Get("HelpClose"), IsCancel = true };
        var progress = new TextBlock { Name = "EditorHelpProgress", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        footer.Children.Add(progress);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { previous, next, close } };
        Grid.SetColumn(buttons, 1); footer.Children.Add(buttons);
        Grid.SetRow(footer, 1); Grid.SetColumnSpan(footer, 2); grid.Children.Add(footer);

        // A smaller window retains room for the actual instructions, not just the index.
        window.SizeChanged += (_, e) => grid.ColumnDefinitions[0].Width = new GridLength(e.NewSize.Width < 600 ? 152 : 205);
        string[] filtered = [];
        string? selected = initial;
        void Filter()
        {
            var terms = (search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            filtered = Topics.Where(t => terms.All(term =>
                EditorLocalization.Get(t).Contains(term, StringComparison.OrdinalIgnoreCase) ||
                EditorLocalization.Get("Help" + t).Contains(term, StringComparison.OrdinalIgnoreCase) ||
                EditorLocalization.DialogContains(t, term) || EditorLocalization.DialogContains("Help" + t, term))).ToArray();
            string? keep = selected;
            list.ItemsSource = filtered;
            list.SelectedIndex = filtered.Length == 0 ? -1 : Math.Max(0, Array.IndexOf(filtered, keep ?? ""));
            RefreshTopic();
        }
        // Walk within one route only. Keep search results scoped to the current filter.
        string[] Route(string key) => FirstProject.Contains(key) ? FirstProject : OptionalCSharp.Contains(key) ? OptionalCSharp : [];
        void Navigate(int delta)
        {
            if (list.SelectedItem is not string key) return;
            var route = Route(key);
            int i = Array.IndexOf(route, key) + delta;
            if (i >= 0 && i < route.Length && filtered.Contains(route[i]))
            {
                list.SelectedItem = route[i];
                list.ScrollIntoView(route[i]);
            }
        }
        void RefreshTopic()
        {
            if (list.SelectedItem is not string key)
            {
                title.Text = EditorLocalization.Get("HelpNoResults");
                description.Text = progress.Text = "";
                previous.IsEnabled = next.IsEnabled = false;
                scroll.Offset = default;
                return;
            }
            selected = key;
            title.Text = EditorLocalization.Get(key);
            description.Text = EditorLocalization.Get("Help" + key);
            scroll.Offset = default;
            var route = Route(key);
            int i = Array.IndexOf(route, key);
            progress.Text = i < 0 ? "" : EditorLocalization.Format(
                ReferenceEquals(route, FirstProject) ? "HelpStepProgress" : "HelpCSharpProgress", i + 1, route.Length);
            previous.IsEnabled = i > 0 && filtered.Contains(route[i - 1]);
            next.IsEnabled = i >= 0 && i + 1 < route.Length && filtered.Contains(route[i + 1]);
        }
        list.SelectionChanged += (_, _) => RefreshTopic();
        // Present localized titles while retaining stable topic identifiers.
        void LocalizeList() => list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((key, _) =>
            new TextBlock { Text = key is null ? "" : EditorLocalization.Get(key), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 0) });
        LocalizeList();
        // Non-modal guide can be open while the owner switches language. Refresh on reactivation.
        window.Activated += (_, _) =>
        {
            string localizedTitle = EditorLocalization.Get("HelpTitle");
            if (window.Title == localizedTitle) return;
            window.Title = localizedTitle;
            search.PlaceholderText = EditorLocalization.Get("HelpSearch");
            previous.Content = EditorLocalization.Get("HelpPrevious");
            next.Content = EditorLocalization.Get("HelpNext");
            close.Content = EditorLocalization.Get("HelpClose");
            LocalizeList();
            Filter();
        };
        search.TextChanged += (_, _) => Filter();
        previous.Click += (_, _) => Navigate(-1);
        next.Click += (_, _) => Navigate(1);
        close.Click += (_, _) => window.Close();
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

    private Window? _firstProjectGuide;

    /// <summary>Keep one local guide open beside the launcher or scene while the user follows its steps.</summary>
    private void OnFirstProjectHelpClick(object? sender, RoutedEventArgs args)
    {
        if (_firstProjectGuide is { IsVisible: true } existing) { existing.Activate(); return; }
        var guide = EditorHelp.Create("GettingStartedCreate");
        _firstProjectGuide = guide;
        guide.Closed += (_, _) => { if (ReferenceEquals(_firstProjectGuide, guide)) _firstProjectGuide = null; };
        guide.Show(this);
    }

    /// <summary>Open the reference at the selected inspector section.</summary>
    private async void OnInspectorHelpClick(object? sender, RoutedEventArgs args)
    {
        string? topic = (sender as Control)?.Tag as string;
        await EditorHelp.Create(topic).ShowDialog(this);
    }
}
