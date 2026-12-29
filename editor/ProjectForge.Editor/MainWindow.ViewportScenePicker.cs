using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>The current viewport title is an explicit scene switcher, independent of the selected management row.
    /// No dialog is opened and nothing changes until the author chooses a valid other saved scene.</summary>
    private void OnViewportScenePickerClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
            _currentProject is not { } project || _currentScene is not { } active) return;
        var activeFile = Path.GetFileName(active.SceneFilePath);
        var rows = _sceneRows;
        var duplicate = rows.Where(row => row.Id.HasValue).GroupBy(row => row.Id).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();
        var menu = new ContextMenu { MaxHeight = 460, Placement = PlacementMode.BottomEdgeAlignedLeft };
        int index = 0;
        foreach (var row in rows)
        {
            bool current = string.Equals(row.File, activeFile, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            bool valid = row.Id is Guid id && id != Guid.Empty && !duplicate.Contains(row.Id);
            var label = current ? active.Name + " (" + row.File + ")" :
                row.Name is { Length: > 0 } ? row.Name + " (" + row.File + ")" : row.File;
            if (row.Id == project.DefaultScene) label = "★ " + label;
            if (current) label = "● " + label + " · " + EditorLocalization.Get("SceneQuickCurrent");
            else if (!valid) label += " · " + EditorLocalization.Get("SceneQuickUnavailable");
            var choice = new SceneChoice(row.File, label, row.Id);
            var item = new MenuItem { Name = "ViewportSceneChoice" + index++, Tag = choice, IsEnabled = valid && !current,
                Header = new TextBlock { Text = label, MaxWidth = 390, TextTrimming = TextTrimming.CharacterEllipsis } };
            ToolTip.SetTip(item, row.File + (row.Id is Guid exact ? " · " + exact.ToString("D") : ""));
            item.Click += async (_, _) =>
            {
                if (!menu.IsOpen || !item.IsEnabled || choice.Id is not Guid expected) return;
                menu.Close();
                if (!CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
                    !ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
                // The normal dirty-scene choice may save and replace the active snapshot, so verify
                // exact project identity/path and active scene identity/path rather than the old record revision afterward.
                await SwitchSceneAsync(async () =>
                {
                    if (_currentProject is not { } currentProject || _currentScene is not { } currentScene ||
                        currentProject.ProjectId != project.ProjectId ||
                        currentProject.ProjectFilePath != project.ProjectFilePath ||
                        currentScene.SceneId != active.SceneId || currentScene.SceneFilePath != active.SceneFilePath)
                        throw new InvalidDataException(EditorLocalization.Get("SceneQuickChanged"));
                    var target = await _projectService.LoadSceneAsync(currentProject, choice.File);
                    if (target.SceneId != expected)
                        throw new InvalidDataException(EditorLocalization.Get("SceneQuickChanged"));
                    return target;
                }, preserveManagementSelectionOnFailure: true);
            };
            menu.Items.Add(item);
        }
        if(menu.Items.Count==0)
            menu.Items.Add(new MenuItem { Header=EditorLocalization.Get("SceneQuickUnavailable"), IsEnabled=false });
        menu.Closed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(SceneTitleButton.ContextMenu, menu) && !menu.IsOpen)
                SceneTitleButton.ContextMenu = null;
        }, DispatcherPriority.Loaded);
        SceneTitleButton.ContextMenu = menu;
        menu.Open(SceneTitleButton);
    }
}
