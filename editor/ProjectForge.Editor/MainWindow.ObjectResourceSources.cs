using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Expose only resource-bearing single selections, including hidden/locked objects.</summary>
    private void RefreshObjectResourceSourceAction(ForgeSceneEntity? entity)
    {
        bool visible = entity is not null && ObjectResourceSources.MayHaveSources(entity);
        InspectorObjectSources.IsVisible = InspectorObjectSources.IsEnabled = visible;
    }

    /// <summary>Locate one reviewed object source by exact project, draft and selection; never edit the entity or files.</summary>
    private async void OnObjectResourceSourcesClick(object? sender, RoutedEventArgs args)
    {
        if (_hierarchyDrag is not null || !TryInspectorHeaderTarget(out var scene, out var entity) ||
            _currentProject is not { } project) return;
        try
        {
            var sources = ObjectResourceSources.Read(project, entity);
            if (sources.Length == 0) { SetStatus(EditorLocalization.Get("DockNoSource")); return; }
            ObjectResourceSource? chosen;
            _confirming = true;
            try
            {
                chosen = await new ObjectResourceSourcesWindow(entity, sources, source => ObjectResourceSources.Available(project, source))
                    .ShowDialog<ObjectResourceSource?>(this);
            }
            finally { _confirming = false; }
            if (chosen is null) return;
            if (_hierarchyDrag is not null || !TryInspectorHeaderTarget(out var active, out var selected) ||
                !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, active) || selected.Id != entity.Id ||
                !ObjectResourceSources.Read(project, selected).Contains(chosen))
            {
                SetStatus(EditorLocalization.Get("ObjectSourceStale"), warning: true); return;
            }
            if (!ObjectResourceSources.Available(project, chosen))
            { SetStatus(EditorLocalization.Get("ResourceUnavailable"), warning: true); return; }
            SetResourceTab(true);
            if (_resourceDock is { } dock) await dock.LocateAsync(chosen.Kind, chosen.Path);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("ObjectSourcesTitle"), error); }
    }
}
