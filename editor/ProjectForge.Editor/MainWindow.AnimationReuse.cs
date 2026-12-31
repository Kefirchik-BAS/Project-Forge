using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Reuse only on an ordinary sprite without an existing library or linked prefab.</summary>
    private void RefreshAnimationReuseAction(ForgeSceneEntity? entity, SceneAnimationLibrary? library) =>
        AnimationReuseButton.IsEnabled = entity is not null && library is null && entity.PrefabInstance is null &&
            !_fixedObjects.Contains(entity.Id) && !_hiddenObjects.Contains(entity.Id) &&
            ForgeSceneSprite2D.IsValidAssetPath(ForgeSceneSprite2D.ReadAssetPath(entity));

    /// <summary>Read both saved-source and image revisions twice; apply only the complete reviewed library as one edit.</summary>
    private async void OnAnimationReuseClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _selectedEntityId is not Guid id ||
            _groupSelection.Length > 1 || _switching || _saving || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            _hierarchyDrag is not null || _isPanning || _placementAsset is not null || _prefabPlacement is not null ||
            _spritePickerMode || _dockPointer is not null || _brushStroke is not null || _eraseOperation is not null ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _importingSprites ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity || _fixedObjects.Contains(id) ||
            _hiddenObjects.Contains(id) || !AnimationReusePlan.TargetAvailable(entity)) return;
        bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            _selectedEntityId == id && _groupSelection.Length <= 1 && !_fixedObjects.Contains(id) && !_hiddenObjects.Contains(id) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && _prefabPlacement is null && !_spritePickerMode && _dockPointer is null &&
            _brushStroke is null && _eraseOperation is null && _runtimeService is null && !_boundPreviewBusy && !_bindingBusy && !_importingSprites;
        _confirming = true;
        try
        {
            var scenes = await Task.Run(() => _projectService.ListAnimationReuseScenesAsync(project, scene));
            if (!ScopeValid()) return;
            async Task<AnimationReuseSources> List(AnimationReuseScene source)
            {
                if (!ScopeValid() || !scenes.Contains(source)) throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
                return await _projectService.ReadAnimationReuseSourcesAsync(project, source);
            }
            async Task<AnimationReuseReview> Inspect(AnimationReuseSources listed, AnimationReuseSource selection, CancellationToken token)
            {
                if (!ScopeValid() || !scenes.Contains(listed.Scene)) throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
                var checkedLibrary = await _projectService.InspectAnimationReuseAsync(project, listed, selection, entity, token);
                if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("AnimationReuseChanged"));
                return checkedLibrary;
            }
            var review = await new AnimationReuseWindow(scenes, entity, List, Inspect,Path.GetDirectoryName(project.ProjectFilePath)!).ShowDialog<AnimationReuseReview?>(this);
            if (review is null) return;
            var current = await Inspect(new(review.Scene, review.Revision, [review.Source]), review.Source, CancellationToken.None);
            if (!ScopeValid() || current.Revision != review.Revision || !review.Assets.SequenceEqual(current.Assets))
            { SetStatus(EditorLocalization.Get("AnimationReuseChanged"), warning: true); return; }
            var library = AnimationReusePlan.Clone(current.Library);
            _animationOwner = id; _animationClipId = library.DefaultId;
            CommitAnimationEntity(scene, library.Write(entity), 0);
            SetStatus(EditorLocalization.Format("AnimationReuseDone", library.Clips.Length));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("AnimationReuseTitle"), error); }
        finally { _confirming = false; }
    }
}
