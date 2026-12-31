using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Keep active filters discoverable even when a command sets them programmatically.</summary>
    private bool HasStudioFilter => !string.IsNullOrEmpty(InspectorSearch.Text) || InspectorFavoritesOnly.IsChecked == true;

    /// <summary>Opening a filter from code must not take keyboard focus from the current editor.</summary>
    private void RevealActiveStudioFilter()
    {
        if (!HasStudioFilter) return;
        StudioInspectorFilterHost.IsVisible = true;
        StudioInspectorFilterToggle.IsChecked = true;
    }

    /// <summary>Keep filtered results explained. A second click selects the query for replacement.</summary>
    private void OnStudioInspectorFilterClick(object? sender, RoutedEventArgs e)
    {
        bool show = StudioInspectorFilterToggle.IsChecked == true || HasStudioFilter;
        StudioInspectorFilterToggle.IsChecked = show;
        StudioInspectorFilterHost.IsVisible = show;
        if (!show) return;
        InspectorSearch.Focus();
        InspectorSearch.SelectAll();
    }
}
