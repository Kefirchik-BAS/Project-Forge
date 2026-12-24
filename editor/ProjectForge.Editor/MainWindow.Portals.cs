using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Assigns a target UUID to the inspector draft using the project's scene names, never an arbitrary path.</summary>
    private async void OnChoosePortalScene(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _selectedEntityId is not Guid entity)
            return;
        try
        {
            var choices = (await _projectService.LoadSceneCatalogAsync(project, scene))
                .Where(level => level.SceneId != scene.SceneId).ToArray();
            if (!ReferenceEquals(scene, _currentScene) || _selectedEntityId != entity) return;
            if (choices.Length == 0)
            {
                SetStatus(EditorLocalization.Get("PortalTargetMissing"));
                return;
            }
            var list = new ComboBox
            {
                ItemsSource = choices.Select(level => level.Name + " (" + Path.GetFileName(level.SceneFilePath) + ")").ToArray(),
                SelectedIndex = Math.Max(0, Array.FindIndex(choices, level => level.SceneId == _portalTarget)),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var dialog = new Window
            {
                Title = EditorLocalization.Get("ChoosePortalScene"),
                Width = 480, Height = 160, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var panel = new StackPanel { Margin = new Thickness(16), Spacing = 12 };
            panel.Children.Add(list);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = EditorLocalization.Get("Cancel") };
            var confirm = new Button { Content = EditorLocalization.Get("ChoosePortalScene") };
            cancel.Click += (_, _) => dialog.Close(-1);
            confirm.Click += (_, _) => dialog.Close(list.SelectedIndex);
            row.Children.Add(cancel);
            row.Children.Add(confirm);
            panel.Children.Add(row);
            dialog.Content = panel;
            // A window-manager close may return default(int); use nullable result to distinguish cancellation.
            int? index = await dialog.ShowDialog<int?>(this);
            if (index is not int chosen || chosen < 0 || chosen >= choices.Length ||
                !ReferenceEquals(scene, _currentScene) || _selectedEntityId != entity) return;
            _portalTarget = choices[chosen].SceneId;
            PortalTargetStatus.Text = choices[chosen].Name;
            TriggerActionChoice.SelectedIndex = 7;
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("ChoosePortalScene"), error); }
    }
}
