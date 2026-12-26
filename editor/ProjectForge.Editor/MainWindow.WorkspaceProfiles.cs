using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly WorkspaceLayoutProfiles _workspaceProfiles = WorkspaceLayoutProfiles.LoadDefault();

    /// <summary>Save and recall named panel/grid snapshots without changing project contents.</summary>
    private async void OnWorkspaceProfilesClick(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen) return;
        await BuildWorkspaceProfilesDialog().ShowDialog(this);
    }

    /// <summary>Build the same profile controls for the modal editor and window regression tests.</summary>
    private Window BuildWorkspaceProfilesDialog()
    {
        string T(string key) => EditorLocalization.Get(key);
        var dialog = new Window
        {
            Title = T("WorkspaceProfiles"), Width = 440, Height = 410, MinWidth = 390, MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        dialog.Content = new ScrollViewer { Content = body };
        body.Children.Add(new TextBlock { Text = T("WorkspaceProfilesHint"), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        var list = new ListBox { Height = 150, Name = "WorkspaceProfileList" };
        body.Children.Add(list);
        var name = new TextBox { Name = "WorkspaceProfileName", PlaceholderText = T("WorkspaceProfileName"), MaxLength = 48 };
        body.Children.Add(name);
        var create = new Button { Content = T("WorkspaceProfileCreate"), Name = "WorkspaceProfileCreate" };
        var update = new Button { Content = T("WorkspaceProfileUpdate"), Name = "WorkspaceProfileUpdate" };
        var remove = new Button { Content = T("WorkspaceProfileRemove"), Name = "WorkspaceProfileRemove" };
        var apply = new Button { Content = T("WorkspaceProfileApply"), Name = "WorkspaceProfileApply" };
        var close = new Button { Content = T("WorkspaceProfileClose") };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { create, update, remove, apply, close })
        {
            button.Margin = new Thickness(0, 0, 6, 6);
            row.Children.Add(button);
        }
        body.Children.Add(row);
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        body.Children.Add(status);

        void RefreshButtons()
        {
            var selected = list.SelectedItem is WorkspaceLayoutProfile;
            update.IsEnabled = remove.IsEnabled = apply.IsEnabled = selected;
            create.IsEnabled = WorkspaceLayoutProfiles.ValidName(name.Text) is { } valid &&
                _workspaceProfiles.Items.Count < WorkspaceLayoutProfiles.Limit &&
                !_workspaceProfiles.Items.Any(item => StringComparer.OrdinalIgnoreCase.Equals(item.Name, valid));
        }
        void RefreshList(string? selected)
        {
            list.ItemsSource = _workspaceProfiles.Items.ToArray();
            list.SelectedItem = _workspaceProfiles.Items.FirstOrDefault(item => item.Name == selected);
            RefreshButtons();
        }
        void Persist(string? selected)
        {
            status.Text = T(_workspaceProfiles.TrySave() ? "WorkspaceProfileSaved" : "WorkspaceProfileSaveFailed");
            RefreshList(selected);
        }

        list.SelectionChanged += (_, _) => RefreshButtons();
        name.TextChanged += (_, _) => RefreshButtons();
        create.Click += (_, _) =>
        {
            if (!_workspaceProfiles.TryAdd(name.Text, CapturePanels())) return;
            var createdName = WorkspaceLayoutProfiles.ValidName(name.Text);
            name.Text = "";
            Persist(createdName);
        };
        update.Click += (_, _) =>
        {
            if (list.SelectedItem is WorkspaceLayoutProfile selected && _workspaceProfiles.TryUpdate(selected.Name, CapturePanels()))
                Persist(selected.Name);
        };
        remove.Click += (_, _) =>
        {
            if (list.SelectedItem is WorkspaceLayoutProfile selected && _workspaceProfiles.TryRemove(selected.Name))
                Persist(null);
        };
        apply.Click += (_, _) =>
        {
            if (list.SelectedItem is not WorkspaceLayoutProfile selected) return;
            ApplyPanelProfile(selected.Layout);
            dialog.Close();
        };
        close.Click += (_, _) => dialog.Close();
        RefreshList(null);
        return dialog;
    }
}
