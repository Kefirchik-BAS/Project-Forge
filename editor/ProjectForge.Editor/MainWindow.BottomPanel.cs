using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    // A temporary collapse is intentionally not part of PanelSizes or any saved named profile.
    private bool _bottomPanelCollapsed;

    /// <summary>Report the currently remembered tab and actual visibility in an always reachable status-bar toggle.</summary>
    private void RefreshBottomPanelToggle(bool visible)
    {
        if (BottomPanelToggleButton is not { } button) return;
        string tab = EditorLocalization.Get(_layout.ResourceTab ? "WorkspaceBottomResources" : "WorkspaceBottomConsole");
        string action = EditorLocalization.Format(visible ? "WorkspaceBottomCollapseHelp" : "WorkspaceBottomRestoreHelp", tab);
        button.IsVisible = _layoutOpen;
        button.IsEnabled = _layoutOpen;
        button.IsChecked = visible;
        button.Content = (visible ? "▾ " : "▴ ") + tab;
        ToolTip.SetTip(button, action);
        Avalonia.Automation.AutomationProperties.SetName(button, action);
        RefreshStudioFooterTabs();
    }

    /// <summary>Temporarily expand the scene while retaining the current bottom tab, independent splitter heights and catalog state.</summary>
    private void OnToggleBottomPanelClick(object? sender, RoutedEventArgs args)
    {
        // Do not cancel another active editing action just to change a pane.
        if (!CanUseResources() || _hierarchyDrag is not null || _isPanning || _brushStroke is not null ||
            _eraseOperation is not null || _dockPointer is not null)
        {
            RefreshBottomPanelToggle(OutputPanelBorder.IsVisible);
            return;
        }
        bool visible = OutputPanelBorder.IsVisible;
        _layout = CapturePanels(); // record the final expanded height before hiding its splitter
        if (visible) _bottomPanelCollapsed = true;
        else
        {
            _bottomPanelCollapsed = false;
            _focusScene = false;
            // A layout with no requested bottom tab opens the console on this explicit action.
            if (!_layout.Output && !_layout.ResourceTab) _layout = _layout with { Output = true };
        }
        ArrangePanels(); // ReleaseResourceDock retains its filter/selection state for restoration.
    }
}
