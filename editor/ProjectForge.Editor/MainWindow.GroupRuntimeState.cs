using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Show the authored runtime state of the group, independent of temporary editor visibility.</summary>
    private void RefreshGroupRuntimeActions(bool group, bool editable)
    {
        var ids = _groupSelection.ToHashSet();
        var entities = _currentScene?.Entities.Where(e => ids.Contains(e.Id)).ToArray() ?? [];
        int enabled = entities.Count(e => e.Enabled), disabled = entities.Length - enabled;
        GroupRuntimePanel.IsVisible = group;
        GroupRuntimeState.Text = EditorLocalization.Format("GroupRuntimeCount", enabled, disabled);
        GroupEnableButton.IsEnabled = GroupEnableMenu.IsEnabled = editable && disabled > 0;
        GroupDisableButton.IsEnabled = GroupDisableMenu.IsEnabled = editable && enabled > 0;
    }

    /// <summary>Enable only the disabled selected members; locked groups and no-ops cannot write history.</summary>
    private void OnGroupEnableClick(object? sender, RoutedEventArgs args) => SetGroupRuntimeState(true);

    /// <summary>Disable only the active selected members; editor hide/lock flags are not runtime state.</summary>
    private void OnGroupDisableClick(object? sender, RoutedEventArgs args) => SetGroupRuntimeState(false);

    /// <summary>Apply a deliberate runtime-enable choice as one reversible authored scene edit.</summary>
    private void SetGroupRuntimeState(bool enabled)
    {
        if (!TryGroupEditTargets(out _, out var scene, out var selected)) return;
        var ids = selected.Where(e => e.Enabled != enabled).Select(e => e.Id).ToHashSet();
        if (ids.Count == 0) return;
        var next = scene.Entities.Select(e => ids.Contains(e.Id) ? e with { Enabled = enabled } : e).ToArray();
        RememberScene();
        _currentScene = scene with { Entities = next };
        RefreshHierarchy(preserveFilter: true, selectionIds: selected.Select(e => e.Id).ToArray());
        SetStatus(EditorLocalization.Format(enabled ? "GroupRuntimeEnabled" : "GroupRuntimeDisabled", ids.Count));
    }
}
