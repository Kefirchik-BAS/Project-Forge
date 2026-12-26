using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Edit the same grid settings used by the viewport and placement tools.</summary>
    private async void OnWorkspaceSettingsClick(object? sender, RoutedEventArgs args)
    {
        string T(string key) => EditorLocalization.Get(key);
        var dialog = new Window { Title = T("WorkspaceSettings"), Width = 380, Height = 465,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        dialog.Content = body;
        var hierarchy = new CheckBox { Content = T("PanelHierarchy"), IsChecked = _layout.Hierarchy };
        var inspector = new CheckBox { Content = T("HeadingInspector"), IsChecked = _layout.Inspector };
        var output = new CheckBox { Content = T("PanelOutput"), IsChecked = _layout.Output };
        body.Children.Add(hierarchy); body.Children.Add(inspector); body.Children.Add(output);
        body.Children.Add(new Separator());
        var grid = new CheckBox { Content = T("WorkspaceGrid"), IsChecked = _showGrid };
        var snap = new CheckBox { Content = T("WorkspaceSnap"), IsChecked = _snapAlways };
        var steps = new[] { 4, 8, 16, 32, 64 };
        var step = new ComboBox { ItemsSource = steps, SelectedIndex = Array.IndexOf(steps, _gridStep),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        body.Children.Add(grid); body.Children.Add(snap);
        body.Children.Add(new TextBlock { Text = T("WorkspaceStep") }); body.Children.Add(step);
        var save = new Button { Content = T("ButtonSave"), HorizontalAlignment = HorizontalAlignment.Right };
        save.Click += (_, _) => dialog.Close(true);
        body.Children.Add(save);
        if (!await dialog.ShowDialog<bool>(this)) return;
        if ((_stampMode || _brushMode) && step.SelectedItem is int size && size != _gridStep) CancelSpritePlacement();
        _showGrid = grid.IsChecked == true;
        _snapAlways = snap.IsChecked == true;
        if (step.SelectedItem is int selected) _gridStep = selected;
        _layout = CapturePanels() with { Hierarchy = hierarchy.IsChecked == true,
            Inspector = inspector.IsChecked == true, Output = output.IsChecked == true };
        _focusScene = false;
        ArrangePanels();
        RefreshGridMenu();
        RenderSceneGrid();
        SavePanels();
    }
}
