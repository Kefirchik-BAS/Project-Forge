using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open reversible workspace settings; closing without Save changes nothing.</summary>
    private async void OnWorkspaceSettingsClick(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen || _dragEntityId.HasValue || _marquee is not null) return;
        await BuildWorkspaceSettingsDialog().ShowDialog(this);
    }

    /// <summary>Build local panel visibility, docking and grid controls with an explicit save action.</summary>
    private Window BuildWorkspaceSettingsDialog()
    {
        string T(string key) => EditorLocalization.Get(key);
        var initial = CapturePanels();
        var dialog = new Window { Title = T("WorkspaceSettings"), Width = 430, Height = 535,
            MinWidth = 360, MinHeight = 390, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        dialog.Content = new ScrollViewer { Content = body };
        var hierarchy = new CheckBox { Content = T("PanelHierarchy"), IsChecked = initial.Hierarchy, Name = "WorkspaceHierarchy" };
        var inspector = new CheckBox { Content = T("HeadingInspector"), IsChecked = initial.Inspector, Name = "WorkspaceInspector" };
        var output = new CheckBox { Content = T("PanelOutput"), IsChecked = initial.Output, Name = "WorkspaceOutput" };
        var resources = new CheckBox { Content = T("DockShow"), IsChecked = initial.ResourceTab, Name = "WorkspaceResourceTab" };
        ToolTip.SetTip(resources, T("DockShowHelp"));
        body.Children.Add(hierarchy); body.Children.Add(inspector); body.Children.Add(output); body.Children.Add(resources);
        body.Children.Add(new Separator());
        body.Children.Add(new TextBlock { Text = T("WorkspaceDocking"), FontWeight = FontWeight.SemiBold });
        var swapped = new CheckBox { Name = "WorkspaceSwapSides", Content = T("WorkspaceInspectorLeft"), IsChecked = initial.SwapSides };
        var fullOutput = new CheckBox { Name = "WorkspaceOutputAcrossWidth", Content = T("WorkspaceOutputAcrossWidth"), IsChecked = initial.OutputAcrossWidth };
        body.Children.Add(swapped); body.Children.Add(fullOutput);
        body.Children.Add(new Separator());
        var grid = new CheckBox { Content = T("WorkspaceGrid"), IsChecked = initial.Visible };
        var snap = new CheckBox { Content = T("WorkspaceSnap"), IsChecked = initial.Snap };
        var steps = new[] { 4, 8, 16, 32, 64 };
        var step = new ComboBox { ItemsSource = steps, SelectedIndex = Array.IndexOf(steps, initial.Step),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        body.Children.Add(grid); body.Children.Add(snap);
        body.Children.Add(new TextBlock { Text = T("WorkspaceStep") }); body.Children.Add(step);
        var save = new Button { Content = T("ButtonSave"), Name = "WorkspaceSave", IsDefault = true };
        var cancel = new Button { Content = T("WorkspaceProfileClose"), Name = "WorkspaceCancel", IsCancel = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        actions.Children.Add(save); actions.Children.Add(cancel); body.Children.Add(actions);
        cancel.Click += (_, _) => dialog.Close();
        save.Click += (_, _) =>
        {
            if (_layoutOpen)
                ApplyPanelProfile(CapturePanels() with { Hierarchy = hierarchy.IsChecked == true,
                    Inspector = inspector.IsChecked == true, Output = output.IsChecked == true, ResourceTab = resources.IsChecked == true,
                    SwapSides = swapped.IsChecked == true, OutputAcrossWidth = fullOutput.IsChecked == true,
                    Visible = grid.IsChecked == true, Snap = snap.IsChecked == true,
                    Step = step.SelectedItem is int size ? size : initial.Step });
            dialog.Close();
        };
        return dialog;
    }
}
