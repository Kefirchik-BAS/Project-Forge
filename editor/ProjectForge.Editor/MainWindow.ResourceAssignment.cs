using Avalonia.Controls;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Assign the resource displayed by this exact browser to the current explicit object selection.</summary>
    private async Task AssignResourceToSelectionAsync(ResourceBrowserView view, Func<ForgeProjectManifest?> resolve, ProjectResourceEntry entry)
    {
        if (entry.Kind is not (ProjectResourceKind.Sprite or ProjectResourceKind.Material) || view.Selected != entry ||
            resolve() is not { } project || _currentScene is not { } scene || TopLevel.GetTopLevel(view) is not Window owner ||
            _confirming || _switching || _saving || _dragEntityId.HasValue || _marquee is not null || _hierarchyDrag is not null ||
            _isPanning || _placementAsset is not null || _brushMode || _stampMode || _spritePickerMode || _brushStroke is not null || _eraseOperation is not null ||
            _dockPointer is not null || _runtimeService is not null || _boundPreviewBusy || _bindingBusy ||
            OwnedWindows.Any(w => w.IsVisible && w.IsDialog && w != owner)) return;
        var selected = SelectedIds();
        var ids = selected.ToHashSet();
        if (ids.Count == 0) return; // Never create a surprise object from a resource browser assignment.
        if (ids.Count > SceneResourceAssignment.SelectionLimit)
        { SetStatus(EditorLocalization.Format("ResourceAssignLimit", SceneResourceAssignment.SelectionLimit), warning: true); return; }
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        var locked = _fixedObjects.ToHashSet(); var hidden = _hiddenObjects.ToHashSet();
        bool ScopeValid() => ReferenceEquals(resolve(), project) && ReferenceEquals(project, _currentProject) &&
            ReferenceEquals(scene, _currentScene) && view.Selected == entry && ids.SetEquals(SelectedIds()) &&
            locked.SetEquals(_fixedObjects) && hidden.SetEquals(_hiddenObjects) && !_saving && !_switching &&
            !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null && !_isPanning &&
            _placementAsset is null && !_brushMode && !_stampMode && !_spritePickerMode && _brushStroke is null && _eraseOperation is null &&
            _dockPointer is null && _runtimeService is null && !_boundPreviewBusy && !_bindingBusy;

        async Task<ResourceAssignmentReview> ReviewAsync()
        {
            if (!ScopeValid()) throw new InvalidOperationException(EditorLocalization.Get("ResourceAssignChanged"));
            if (entry.Kind == ProjectResourceKind.Sprite)
            {
                var image = await SceneSpriteSwap.ReadTargetAsync(root, entry);
                if (!ScopeValid()) throw new InvalidOperationException(EditorLocalization.Get("ResourceAssignChanged"));
                return new(entry, image.Digest, image.Size, image.Bytes, null,
                    SceneResourceAssignment.Rows(scene, ids, entry, image.Size, null, locked, hidden));
            }
            if (entry.Identity is not Guid id || entry.RelativePath != ProjectResourceCatalog.MaterialKey(id) ||
                project.Materials.SingleOrDefault(m => m.Id == id) is not { } material)
                throw new InvalidDataException(EditorLocalization.Get("ResourceAssignChanged"));
            var disk = await _projectService.OpenAsync(project.ProjectFilePath);
            if (!ScopeValid() || disk.ProjectId != project.ProjectId || disk.SourceRevision != project.SourceRevision ||
                disk.Materials.SingleOrDefault(m => m.Id == id) != material)
                throw new InvalidDataException(EditorLocalization.Get("ResourceAssignChanged"));
            return new(entry, null, null, null, material,
                SceneResourceAssignment.Rows(scene, ids, entry, null, material, locked, hidden));
        }

        _confirming = true;
        bool suspendMain = owner != this && !owner.IsDialog && IsEnabled;
        if (suspendMain) IsEnabled = false;
        try
        {
            var review = await ReviewAsync();
            if (!ScopeValid()) return;
            if (!await new ResourceAssignmentWindow(review).ShowDialog<bool>(owner)) return;
            var current = await ReviewAsync();
            if (!ScopeValid() || !current.CanApply || current.Digest != review.Digest || current.Size != review.Size ||
                current.Material != review.Material || !current.Rows.SequenceEqual(review.Rows))
            { SetStatus(EditorLocalization.Get("ResourceAssignChanged"), warning: true); return; }
            var next = SceneResourceAssignment.Apply(scene, current);
            if (ReferenceEquals(next, scene)) return;
            RememberScene();
            _currentScene = next;
            if (entry.Kind == ProjectResourceKind.Sprite) { SceneCanvas.Children.Clear(); ClearSpriteCache(); }
            RefreshHierarchy(preserveFilter: true, selectionIds: selected);
            SetStatus(EditorLocalization.Format("ResourceAssignDone", current.Rows.Count(row => row.Changed)));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("ResourceAssignTitle"), error); }
        finally { _confirming = false; if (suspendMain) IsEnabled = true; }
    }
}
