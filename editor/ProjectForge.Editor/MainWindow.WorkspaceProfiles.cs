using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly WorkspaceLayoutProfiles _workspaceProfiles = WorkspaceLayoutProfiles.LoadDefault();
    private PanelSizes? _previousPresetLayout;
    private enum WorkspacePreset { Scene, Resources, Console }

    /// <summary>One-click layouts preserve the current grid and never alter custom profile snapshots.</summary>
    private static PanelSizes WorkspacePresetLayout(WorkspacePreset preset, PanelSizes current)
    {
        // Start from familiar side docks, and give the active tool only the space it needs.
        var layout = new PanelSizes(Step: current.Step, Snap: current.Snap, Visible: current.Visible);
        return preset switch
        {
            WorkspacePreset.Scene => layout with { Output = false },
            WorkspacePreset.Resources => layout with { Output = false, ResourceTab = true,
                ResourceHeight = 245, OutputAcrossWidth = true },
            WorkspacePreset.Console => layout with { Output = true, Bottom = 205, OutputAcrossWidth = true },
            _ => current
        };
    }

    /// <summary>Do not interrupt a scene gesture, active resource drag, modal, save or switch.</summary>
    private bool CanSwitchWorkspacePreset() => CanUseResources() && !_isPanning && _brushStroke is null &&
        _eraseOperation is null && _dockPointer is null;

    /// <summary>Capture the layout immediately before an actual preset change; a repeated choice is a no-op.</summary>
    private void ApplyWorkspacePreset(WorkspacePreset preset)
    {
        if (!CanSwitchWorkspacePreset()) return;
        var current = CapturePanels();
        var next = WorkspacePresetLayout(preset, current);
        if (next == current && !_focusScene) return;
        _previousPresetLayout = current;
        ApplyPanelProfile(next);
        RefreshWorkspaceProfileMenu();
    }

    /// <summary>Recall the previous layout, keeping current grid settings and allowing a direct switch back.</summary>
    private void RestorePreviousWorkspacePreset()
    {
        if (!CanSwitchWorkspacePreset() || _previousPresetLayout is not { } previous) return;
        var current = CapturePanels();
        var next = previous with { Step = current.Step, Snap = current.Snap, Visible = current.Visible };
        if (next == current && !_focusScene) return;
        _previousPresetLayout = current;
        ApplyPanelProfile(next);
        RefreshWorkspaceProfileMenu();
    }


    /// <summary>Refresh the top-level workspace menu after layout, language or profile changes.</summary>
    private void RefreshWorkspaceProfileMenu()
    {
        if (QuickWorkspaceProfilesMenu is not { } menu) return;
        menu.IsEnabled = _layoutOpen;
        menu.Items.Clear();
        if (!_layoutOpen) return;

        foreach (var (preset, label) in new[] {
            (WorkspacePreset.Scene, "WorkspacePresetScene"),
            (WorkspacePreset.Resources, "WorkspacePresetResources"),
            (WorkspacePreset.Console, "WorkspacePresetConsole") })
        {
            var item = new MenuItem { Header = EditorLocalization.Get(label), Name = label, Tag = preset };
            item.Click += (_, _) => ApplyWorkspacePreset(preset);
            menu.Items.Add(item);
        }
        var previous = new MenuItem { Header = EditorLocalization.Get("WorkspacePresetPrevious"),
            Name = "WorkspacePresetPrevious", IsEnabled = _previousPresetLayout is not null };
        previous.Click += (_, _) => RestorePreviousWorkspacePreset();
        menu.Items.Add(previous);
        menu.Items.Add(new Separator());

        if (_workspaceProfiles.Items.Count == 0)
            menu.Items.Add(new MenuItem { Header = EditorLocalization.Get("WorkspaceQuickEmpty"), IsEnabled = false });
        foreach (var profile in _workspaceProfiles.Items)
        {
            // A TextBlock renders user-entered names literally, including underscores.
            var item = new MenuItem { Header = new TextBlock { Text = profile.Name }, Tag = profile };
            item.Click += OnQuickWorkspaceProfileClick;
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var manage = new MenuItem { Header = EditorLocalization.Get("WorkspaceQuickManage") };
        manage.Click += OnWorkspaceProfilesClick;
        menu.Items.Add(manage);
    }

    /// <summary>Apply a still-current snapshot directly, without modifying its saved settings.</summary>
    private void OnQuickWorkspaceProfileClick(object? sender, RoutedEventArgs args)
    {
        if (sender is MenuItem { Tag: WorkspaceLayoutProfile profile } &&
            _layoutOpen && _workspaceProfiles.Items.Contains(profile))
            ApplyPanelProfile(profile.Layout);
    }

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
            RefreshWorkspaceProfileMenu();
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
