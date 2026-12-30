using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Choose (but never create) a project template using the launcher's existing option identities.</summary>
internal sealed class ProjectTemplateBrowserWindow : Window
{
    private readonly ProjectTemplateEntry[] _entries;
    private readonly ComboBox _category = new() { Name = "TemplateCatalogCategory", MinWidth = 160 };
    private readonly CheckBox _availableOnly = new() { Name = "TemplateCatalogAvailableOnly" };
    private readonly TextBox _search = new() { Name = "TemplateCatalogSearch", MaxLength = 128 };
    private readonly ListBox _list = new() { Name = "TemplateCatalogList" };
    private readonly TextBlock _firstSteps = new() { Name = "TemplateCatalogFirstSteps", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSkyBlue };
    private readonly TextBlock _count = new() { Name = "TemplateCatalogCount", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
    private readonly TextBlock _title = new() { Name = "TemplateCatalogSelectedTitle", FontSize = 21, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _group = new() { Name = "TemplateCatalogSelectedGroup", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
    private readonly TextBlock _description = new() { Name = "TemplateCatalogDescription", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _availability = new() { Name = "TemplateCatalogAvailability", TextWrapping = TextWrapping.Wrap };
    private readonly Button _choose = new() { Name = "TemplateCatalogChoose", IsEnabled = false, IsDefault = true, MinWidth = 128 };
    private sealed record CategoryChoice(ProjectTemplateCategory? Value, string Label, bool Recommended = false) { public override string ToString() => Label; }
    private static string T(string key) => EditorLocalization.Get(key);

    /// <summary>Keep the original selection until explicit confirmation; search and filtering stay draft-only.</summary>
    internal ProjectTemplateBrowserWindow(ProjectTemplateEntry[] entries, string? selectedId)
    {
        _entries = entries;
        Title = T("TemplateCatalogTitle"); Width = 840; Height = 560; MinWidth = 640; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _category.ItemsSource = new[] { new CategoryChoice(null, T("TemplateCatalogRecommended"), true), new CategoryChoice(null, T("TemplateCatalogAll")) }.Concat(
            entries.Select(e => e.Category).Distinct().Order().Select(category =>
                new CategoryChoice(category, T(ProjectTemplateCatalog.CategoryKey(category))))).ToArray();
        _category.SelectedIndex = selectedId is null || ProjectTemplateCatalog.Recommended(entries).Any(entry => entry.Id == selectedId) ? 0 : 1;
        _availableOnly.Content = T("TemplateCatalogAvailableOnly");
        _search.PlaceholderText = T("TemplateCatalogSearch");
        _choose.Content = T("TemplateCatalogChoose");
        var cancel = new Button { Name = "TemplateCatalogCancel", Content = T("Cancel"), IsCancel = true, MinWidth = 96 };
        _list.ItemTemplate = new FuncDataTemplate<ProjectTemplateEntry>((entry, _) => entry is null ? null :
            new StackPanel
            {
                Spacing = 3, Margin = new Thickness(5, 6),
                Children =
                {
                    new TextBlock { Text = entry.Title, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = T(ProjectTemplateCatalog.CategoryKey(entry.Category)) +
                        (entry.Available ? "" : " · " + T("TemplateCatalogUnavailableShort")),
                        FontSize = 12, Opacity = .8, TextWrapping = TextWrapping.Wrap }
                }
            });
        var filters = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
        filters.Children.Add(_category);
        Grid.SetColumn(_search, 1); filters.Children.Add(_search);
        Grid.SetColumn(_availableOnly, 2); filters.Children.Add(_availableOnly);
        var header = new StackPanel { Spacing = 9, Children =
        {
            new TextBlock { Text = T("TemplateCatalogTitle"), FontSize = 21, FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = T("TemplateCatalogHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .85 },
            filters, _count
        }};
        _choose.Classes.Add("primary");
        var details = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#202732")), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16), Child = new ScrollViewer
            {
                Content = new StackPanel { Spacing = 14, Children = { _title, _group, _description, _firstSteps, _availability } }
            }
        };
        var body = new Grid { ColumnDefinitions = new("1.1*,6,*"), ColumnSpacing = 4 };
        body.ColumnDefinitions[0].MinWidth=215; body.ColumnDefinitions[2].MinWidth=245;
        StudioDialog.Divider(body,1,0,"TemplateStudioDivider");
        body.Children.Add(_list); Grid.SetColumn(details, 2); body.Children.Add(details);
        KeyDown+=(_,e)=>{
            if(e.Key==Key.F&&e.KeyModifiers==KeyModifiers.Control)
            { _search.Focus(); _search.SelectAll(); e.Handled=true; }
        };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _choose } };
        var root = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 12, Margin = new Thickness(16) };
        root.Children.Add(header); Grid.SetRow(body, 1); root.Children.Add(body); Grid.SetRow(footer, 2); root.Children.Add(footer);
        Content = root;
        _category.SelectionChanged += (_, _) => Refresh();
        _availableOnly.IsCheckedChanged += (_, _) => Refresh();
        _search.TextChanged += (_, _) =>
        {
            // Search starts across the complete catalog from the curated home view.
            // A category the author explicitly selected remains scoped.
            if ((_category.SelectedItem as CategoryChoice)?.Recommended == true && !string.IsNullOrWhiteSpace(_search.Text))
                _category.SelectedIndex = 1;
            Refresh();
        };
        _list.SelectionChanged += (_, _) => ShowSelection();
        _list.DoubleTapped += (_, _) => Confirm();
        _choose.Click += (_, _) => Confirm();
        cancel.Click += (_, _) => Close();
        Opened += (_, _) => _search.Focus();
        Refresh(selectedId);
    }

    /// <summary>Retain a still-visible row; no match clears the details and disables confirmation.</summary>
    private void Refresh(string? preferredId = null)
    {
        string? selected = preferredId ?? (_list.SelectedItem as ProjectTemplateEntry)?.Id;
        var rows = CurrentRows();
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault(e => e.Id == selected) ?? rows.FirstOrDefault(e => e.Available) ?? rows.FirstOrDefault();
        _count.Text = EditorLocalization.Format("TemplateCatalogCount", rows.Length, _entries.Length);
        ShowSelection();
    }

    /// <summary>Evaluate the raw live controls, including before a delayed text-change notification.</summary>
    private ProjectTemplateEntry[] CurrentRows()
    {
        var category = _category.SelectedItem as CategoryChoice;
        return category?.Recommended == true
            ? ProjectTemplateCatalog.Recommended(_entries).Where(row => row.Matches(_search.Text)).ToArray()
            : ProjectTemplateCatalog.Filter(_entries, category?.Value, _availableOnly.IsChecked == true, _search.Text);
    }

    /// <summary>Explain missing optional assets without offering a broken selection.</summary>
    private void ShowSelection()
    {
        var selected = _list.SelectedItem as ProjectTemplateEntry;
        _title.Text = selected?.Title ?? T("TemplateCatalogNoResults");
        _group.Text = selected is null ? "" : T(ProjectTemplateCatalog.CategoryKey(selected.Category));
        _description.Text = selected?.Description ?? T("TemplateCatalogNoResultsHelp");
        var guide = selected is null ? null : ProjectTemplateCatalog.FirstProjectGuide(selected.Id);
        _firstSteps.IsVisible = selected?.Available == true && guide is not null;
        _firstSteps.Text = guide is null ? "" : T(guide);
        _availability.Text = selected?.Availability ?? "";
        _availability.Foreground = selected?.Available == true ? Brushes.LightGreen : Brushes.Gold;
        _choose.IsEnabled = selected?.Available == true;
    }

    /// <summary>Return only the exact available option ID to the launcher, even on keyboard or double-click.</summary>
    private void Confirm()
    {
        if (_list.SelectedItem is ProjectTemplateEntry { Available: true } selected && CurrentRows().Any(row => row.Id == selected.Id))
            Close(selected.Id);
    }
}
