using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a project-scoped browser; apply no operation until an entry is explicitly activated.</summary>
    private async void OnResourceBrowserClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || !_layoutOpen || _dragEntityId.HasValue || _marquee is not null ||
            _switching || _confirming || _saving) return;
        var chosen = await BuildResourceBrowser(project).ShowDialog<ProjectResourceEntry?>(this);
        if (chosen is not null && ReferenceEquals(project, _currentProject))
            await NavigateResourceAsync(project, chosen);
    }

    /// <summary>Combine filesystem metadata with stable material IDs and already-known scene display names.</summary>
    private ResourceBrowserWindow BuildResourceBrowser(ForgeProjectManifest project)
    {
        var root = Path.GetDirectoryName(project.ProjectFilePath)!;
        var sceneRows = _sceneRows.Select(row => _currentScene is { } current &&
            Path.GetFileName(current.SceneFilePath) == row.File ? row with { Name = current.Name, Id = current.SceneId } : row).ToArray();
        var materials = project.Materials.Select(m => new ProjectResourceEntry(ProjectResourceKind.Material, m.Name,
            "Project.forgeproj#materials/" + m.Id.ToString("D"), Identity: m.Id)).ToArray();
        bool CanOpen(ProjectResourceEntry entry) => entry.Kind != ProjectResourceKind.Graph ||
            entry.Identity is Guid id && entry.RelativePath == ProjectService.SceneGraphRelative(id) &&
            sceneRows.Count(row => row.Id == id) == 1;
        return new ResourceBrowserWindow(() => Task.Run(() =>
        {
            var scan = ProjectResourceCatalog.Scan(root);
            var files = scan.Entries.Select(e =>
            {
                if (e.Kind == ProjectResourceKind.Scene &&
                    sceneRows.FirstOrDefault(row => "Scenes/" + row.File == e.RelativePath) is { } scene)
                    return e with { Name = scene.Name ?? e.Name, Identity = scene.Id };
                if (e.Kind == ProjectResourceKind.Graph &&
                    sceneRows.FirstOrDefault(row => row.Id == e.Identity) is { Name: { Length: > 0 } name })
                    return e with { Name = name };
                return e;
            });
            return new ProjectResourceSnapshot(files.Concat(materials).OrderBy(e => e.Kind)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.RelativePath, StringComparer.Ordinal)
                .ToArray(), scan.Incomplete);
        }), e => ReferenceEquals(project, _currentProject) && ProjectResourceCatalog.IsAvailable(root, e)
            ? LoadSpriteBitmap(e.RelativePath) : null, CanOpen);
    }

    /// <summary>Make the chosen specialized list visible without changing authored scene content.</summary>
    private void RevealResourceList(Control list)
    {
        var panels = CapturePanels();
        if (_focusScene || !panels.Hierarchy) ApplyPanelProfile(panels with { Hierarchy = true });
        foreach (var expander in list.GetLogicalAncestors().OfType<Expander>()) expander.IsExpanded = true;
        list.BringIntoView();
        list.Focus();
    }

    /// <summary>Use the existing editor actions, revalidating the exact project, path and UUID before opening.</summary>
    private async Task NavigateResourceAsync(ForgeProjectManifest project, ProjectResourceEntry entry)
    {
        if (!ReferenceEquals(project, _currentProject) || _saving || _switching || _confirming ||
            _dragEntityId.HasValue || _marquee is not null) return;
        var root = Path.GetDirectoryName(project.ProjectFilePath)!;
        if (entry.Kind == ProjectResourceKind.Material)
        {
            if (entry.Identity is Guid materialId && project.Materials.Any(m => m.Id == materialId))
                await EditMaterialsAsync(materialId);
            else SetStatus(EditorLocalization.Get("ResourceUnavailable"));
            return;
        }
        if (!ProjectResourceCatalog.IsAvailable(root, entry))
        { SetStatus(EditorLocalization.Get("ResourceUnavailable")); return; }
        try
        {
            switch (entry.Kind)
            {
                case ProjectResourceKind.Sprite:
                    RefreshSpriteAssets(entry.RelativePath);
                    if (SpriteAssetsList.SelectedItem is SpriteAssetEntry selected && selected.AssetPath == entry.RelativePath)
                        RevealResourceList(SpriteAssetsList);
                    else SetStatus(EditorLocalization.Get("ResourceUnavailable"));
                    break;
                case ProjectResourceKind.Prefab:
                    var prefab = Path.GetFileName(entry.RelativePath);
                    RefreshPrefabs(prefab);
                    if (PrefabFilesList.SelectedItem as string == prefab) RevealResourceList(PrefabFilesList);
                    else SetStatus(EditorLocalization.Get("ResourceUnavailable"));
                    break;
                case ProjectResourceKind.Audio:
                    await new AudioAssetWindow(root, entry.RelativePath).ShowDialog(this);
                    break;
                case ProjectResourceKind.Code:
                    await new ProjectCodeWindow(project, Path.GetFileName(entry.RelativePath)).ShowDialog(this);
                    break;
                case ProjectResourceKind.Scene:
                    var file = Path.GetFileName(entry.RelativePath);
                    if (file != Path.GetFileName(_currentScene?.SceneFilePath))
                        await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, file));
                    break;
                case ProjectResourceKind.Graph:
                    // An orphan graph is visible for diagnostics, but cannot open against the wrong scene.
                    if (entry.Identity is not Guid id || entry.RelativePath != ProjectService.SceneGraphRelative(id))
                    { SetStatus(EditorLocalization.Get("ResourceUnavailable")); return; }
                    var rows = _sceneRows.Where(row => row.Id == id).ToArray();
                    if (rows.Length != 1) { SetStatus(EditorLocalization.Get("ResourceUnavailable")); return; }
                    if (_currentScene?.SceneId != id &&
                        !await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, rows[0].File))) return;
                    if (_currentScene?.SceneId == id)
                        OnSceneGraphClick(this, new RoutedEventArgs());
                    else SetStatus(EditorLocalization.Get("ResourceUnavailable"));
                    break;
            }
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("ResourceBrowser"), error); }
    }
}
