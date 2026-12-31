using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Expose creation even when the object has no existing animation library.</summary>
    private void RefreshNewAnimationClipAction(ForgeSceneEntity? entity, SceneAnimationLibrary? library)
    {
        bool available=entity is not null && _groupSelection.Length<=1 && !_fixedObjects.Contains(entity.Id) &&
            !_hiddenObjects.Contains(entity.Id) && entity.PrefabInstance is null;
        int capacity=available?NewAnimationClipPlan.Capacity(library):0;
        NewAnimationClipButton.IsEnabled=capacity>0;
        ReadyAnimationClipButton.IsEnabled=capacity>=ReadyAnimationCatalog.Frames;
    }

    /// <summary>Create one independently named clip from existing images or direct atlas regions without replacing other clips.</summary>
    private async void OnNewAnimationClipClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _selectedEntityId is not Guid id ||
            _groupSelection.Length > 1 || _switching || _saving || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            _hierarchyDrag is not null || _isPanning || _placementAsset is not null || _spritePickerMode || _dockPointer is not null ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _importingSprites ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity || _fixedObjects.Contains(id) ||
            _hiddenObjects.Contains(id) || entity.PrefabInstance is not null) return;
        var library = SceneAnimationLibrary.Read(entity);
        int capacity = NewAnimationClipPlan.Capacity(library);
        if (capacity <= 0) return;
        bool ready=ReferenceEquals(sender,ReadyAnimationClipButton);
        if(ready&&capacity<ReadyAnimationCatalog.Frames)return;
        var names = (library?.Clips.Select(c => c.Name) ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            _selectedEntityId == id && _groupSelection.Length <= 1 && !_fixedObjects.Contains(id) && !_hiddenObjects.Contains(id) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && !_spritePickerMode && _dockPointer is null &&
            _runtimeService is null && !_boundPreviewBusy && !_bindingBusy && !_importingSprites;
        _confirming = true;
        try
        {
            var entries = await Task.Run(() => ProjectResourceCatalog.Scan(root).Entries.Where(e => e.Kind == ProjectResourceKind.Sprite).ToArray());
            if (!ScopeValid()) return;
            if(ready)
            {
                var choice=await new ReadyAnimationClipWindow(capacity,names,entity.Name+" ["+id.ToString("D")+"]")
                    .ShowDialog<ReadyAnimationClipWindow.Result?>(this);
                if(choice is null||!ScopeValid()||!ReadyAnimationCatalog.Entries.Contains(choice.Entry)||
                    !SceneAnimationLibrary.ValidName(choice.Name)||names.Contains(choice.Name)||choice.Fps is <1 or >60)return;
                using var atlas=ReadyAnimationCatalog.EncodeAtlas(choice.Entry);
                string expected=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(atlas.ToArray()));
                string path=GeneratedSpriteFile.FindOrCreate(root,entries.Select(e=>e.RelativePath),"Prototype-Animation-"+choice.Entry.Id,atlas);
                var entry=new ProjectResourceEntry(ProjectResourceKind.Sprite,Path.GetFileName(path),path);
                var request=new NewAnimationClipRequest(choice.Name,choice.Fps,choice.Loop,true,
                    ReadyAnimationCatalog.Columns,ReadyAnimationCatalog.Rows,[entry]);
                var checkedClip=await NewAnimationClipPlan.InspectAsync(root,request,capacity,names,CancellationToken.None);
                if(!ScopeValid()||checkedClip.Assets.Single().Digest!=expected)
                {SetStatus(EditorLocalization.Get("NewAnimationClipChanged"),warning:true);return;}
                var (readyLibrary,readyClip)=NewAnimationClipPlan.Append(library,checkedClip);
                RefreshSpriteAssets(path,revealSelection:false);
                if(!ScopeValid())return;
                _animationOwner=id;_animationClipId=readyClip;
                CommitAnimationEntity(scene,readyLibrary.Write(entity),0);
                if(_resourceDock is {} dock)_=dock.RefreshAsync();
                if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
                SetStatus(EditorLocalization.Format("NewAnimationClipDone",choice.Name));
                return;
            }
            var paths = entries.Select(e => e.RelativePath).ToHashSet(StringComparer.Ordinal);
            async Task<NewAnimationClipReview> Inspect(NewAnimationClipRequest request, CancellationToken token)
            {
                if (!ScopeValid() || request.Entries.Any(e => !paths.Contains(e.RelativePath)))
                    throw new InvalidDataException(EditorLocalization.Get("NewAnimationClipChanged"));
                var checkedClip = await NewAnimationClipPlan.InspectAsync(root, request, capacity, names, token);
                if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("NewAnimationClipChanged"));
                return checkedClip;
            }
            var review = await new NewAnimationClipWindow(entries, capacity, names, entity.Name + " [" + id.ToString("D") + "]", Inspect,root)
                .ShowDialog<NewAnimationClipReview?>(this);
            if (review is null) return;
            var current = await Inspect(review.Request, CancellationToken.None);
            if (!ScopeValid() || !review.Assets.SequenceEqual(current.Assets) || !review.Frames.SequenceEqual(current.Frames))
            { SetStatus(EditorLocalization.Get("NewAnimationClipChanged"), warning: true); return; }
            var (updated, clip) = NewAnimationClipPlan.Append(library, current);
            _animationOwner = id; _animationClipId = clip;
            CommitAnimationEntity(scene, updated.Write(entity), 0);
            SetStatus(EditorLocalization.Format("NewAnimationClipDone", current.Request.Name));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("NewAnimationClipTitle"), error); }
        finally { _confirming = false; }
    }
}
