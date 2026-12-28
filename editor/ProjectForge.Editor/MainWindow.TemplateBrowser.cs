using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Snapshot the actual launcher choices, including optional examples disabled in this build.</summary>
    private ProjectTemplateEntry[] TemplateCatalogEntries() => ProjectTemplateChoice.Items.OfType<ComboBoxItem>()
        .Where(item => !string.IsNullOrEmpty(item.Name))
        .Select(item => ProjectTemplateCatalog.Describe(item.Name!, item.Content?.ToString() ?? item.Name!, item.IsEnabled)).ToArray();

    /// <summary>Explain the selected template in place, keeping the compact combo as a quick selector.</summary>
    private void RefreshTemplateSummary()
    {
        var selected = ProjectTemplateChoice.SelectedItem as ComboBoxItem;
        var description = selected is { Name: not null } ?
            ProjectTemplateCatalog.Describe(selected.Name, selected.Content?.ToString() ?? selected.Name, selected.IsEnabled) : null;
        ProjectTemplateSummary.Text = description is null ? "" : description.Description +
            (description.Available ? "" : "\n" + description.Availability) +
            (description.Id == "TemplateEmptyOption" ? "\n" + EditorLocalization.Get("TemplateFirstLauncherHint") : "");
    }

    /// <summary>Choose a template without creating a project or changing the entered project name.</summary>
    private async void OnBrowseProjectTemplates(object? sender, RoutedEventArgs e)
    {
        if (_currentProject is not null) return;
        var selected = await new ProjectTemplateBrowserWindow(TemplateCatalogEntries(),
            (ProjectTemplateChoice.SelectedItem as ComboBoxItem)?.Name).ShowDialog<string?>(this);
        if (selected is null || _currentProject is not null) return;
        // Recheck the live option after the modal returns. Never convert an unavailable or stale result to Empty.
        var item = ProjectTemplateChoice.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(candidate => candidate.Name == selected && candidate.IsEnabled);
        if (item is not null)
        {
            ProjectTemplateChoice.SelectedItem = item;
            RefreshTemplateSummary();
        }
    }
}
