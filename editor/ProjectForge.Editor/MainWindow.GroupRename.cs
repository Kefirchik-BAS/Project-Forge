using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Review the exact selected names, then change only name fields in one scene-history operation.</summary>
    private async void OnGroupRenameClick(object? sender, RoutedEventArgs args)
    {
        if (!TryGroupEditTargets(out var project, out var scene, out var selected) || _brushStroke is not null) return;
        var selection = SelectedIds();
        var ids = selected.Select(entity => entity.Id).ToHashSet();
        GroupRenameRequest? request;
        _confirming = true;
        try { request = await new GroupRenameWindow(scene, ids).ShowDialog<GroupRenameRequest?>(this); }
        catch (Exception error) { ReportError(EditorLocalization.Get("GroupRenameTitle"), error); return; }
        finally { _confirming = false; }
        if (request is null) return;
        if (!TryGroupEditTargets(out var currentProject, out var currentScene, out var currentSelected) ||
            !ReferenceEquals(project, currentProject) || !ReferenceEquals(scene, currentScene) ||
            !ids.SetEquals(currentSelected.Select(entity => entity.Id)))
        { SetStatus(EditorLocalization.Get("GroupRenameStale"), warning: true); return; }
        var review = GroupRenamePlan.Review(scene, ids, request);
        if (!review.CanApply) { SetStatus(EditorLocalization.Get(review.Error ?? "GroupRenameBlocked")); return; }
        var next = GroupRenamePlan.Apply(scene, review);
        if (ReferenceEquals(next, scene)) { SetStatus(EditorLocalization.Get("GroupRenameStale")); return; }
        RememberScene();
        _currentScene = next;
        RefreshHierarchy(selectionIds: selection);
        SetStatus(EditorLocalization.Format("GroupRenameDone", review.Rows.Count(row => row.Changed)));
    }
}
