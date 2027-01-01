using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

public partial class MainWindow
{
#if FORGE_EDITOR_TEST
    private string? _spriteBatchTemplatesTestRoot;
#endif
    /// <summary>Local preferences scoped to the current project, independent of authored scene state.</summary>
    private SpriteBatchTemplateStore? CurrentSpriteBatchTemplates(Guid projectId)
    {
        try
        {
#if FORGE_EDITOR_TEST
            if(_spriteBatchTemplatesTestRoot is not null)return new(_spriteBatchTemplatesTestRoot,projectId);
#endif
            return SpriteBatchTemplateStore.ForProject(projectId);
        }
        catch(Exception error) when(SpriteBatchTemplatesWindow.StorageError(error)){return null;}
    }
    /// <summary>Open a separate reviewed creation workflow, without altering the source selection or any existing object.</summary>
    private Task CreateSpriteBatchAsync(ResourceBrowserView view, Func<ForgeProjectManifest?> resolve, ProjectResourceEntry entry)
    {
        if(entry.Kind!=ProjectResourceKind.Sprite||view.Selected!=entry||resolve() is not {} project||
            _currentScene is not {} scene||TopLevel.GetTopLevel(view) is not Window owner)return Task.CompletedTask;
        return CreateSpriteBatchCoreAsync(project,scene,owner,entry,()=>ReferenceEquals(resolve(),project)&&view.Selected==entry);
    }

    /// <summary>Allow source-free placement from the scene; the catalog basket starts empty.</summary>
    private bool CanOpenViewportSpriteBatch()=>CanOpenViewportAuthoringTools()&&_currentScene is {} scene&&
        ScenePrimitives3D.Read(scene).Length==0&&SceneCanvas.Bounds.Width>0&&SceneCanvas.Bounds.Height>0;

    /// <summary>Open exactly the same reviewed sprite placement workflow from the scene.</summary>
    private async void OnViewportSpriteBatchClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if(!CanOpenViewportSpriteBatch()||_currentProject is not {} project||_currentScene is not {} scene)return;
        await CreateSpriteBatchCoreAsync(project,scene,this,null,()=>true);
    }

    /// <summary>Share the exact snapshot, validation, asset budget and one-undo write path for both entry points.</summary>
    private async Task CreateSpriteBatchCoreAsync(ForgeProjectManifest project,ForgeSceneManifest scene,Window owner,
        ProjectResourceEntry? entry,Func<bool> sourceValid)
    {
        if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||!sourceValid()||
            ScenePrimitives3D.Read(scene).Length!=0||_confirming || _switching || _saving || _dragEntityId.HasValue || _marquee is not null || _hierarchyDrag is not null ||
            _isPanning || _placementAsset is not null || _prefabPlacement is not null || _spritePickerMode || _brushStroke is not null || _stampStart is not null || _eraseOperation is not null || _dockPointer is not null ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _importingSprites ||
            OwnedWindows.Any(w => w.IsVisible && w.IsDialog && w != owner)) return;
        var center = PlacementTransform(new Point(SceneCanvas.Bounds.Width / 2, SceneCanvas.Bounds.Height / 2), false);
        if (center is null) return;
        var priorIds = SelectedIds().ToHashSet();
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid() => sourceValid()&&ReferenceEquals(project, _currentProject) &&
            ReferenceEquals(scene, _currentScene) && priorIds.SetEquals(SelectedIds()) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && _prefabPlacement is null && !_spritePickerMode && _brushStroke is null && _stampStart is null && _eraseOperation is null && _dockPointer is null &&
            _runtimeService is null && !_boundPreviewBusy && !_bindingBusy && !_importingSprites;
        async Task<SpriteBatchVisualReview> Inspect(SpriteBatchRequest request,CancellationToken token,bool visuals)
        {
            if(!ScopeValid()||!SpriteBatchLayout.Valid(request))
                throw new InvalidDataException(EditorLocalization.Get("BatchSpriteChanged"));
            if(scene.Entities.Length>SpriteBatchLayout.MaximumSceneObjects-request.ObjectCount)
                throw new InvalidDataException(EditorLocalization.Get("BatchSpriteSceneLimit"));
            var assets=new List<SpriteBatchAsset>();var thumbnails=new List<Bitmap>();
            long bytes=0;
            try
            {
                foreach(var resource in request.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    var data=await SceneSpriteSwap.ReadTargetAsync(root,resource);
                    if((bytes+=data.Bytes.Length)>SpriteBatchLayout.ByteLimit)
                        throw new InvalidDataException(EditorLocalization.Get("BatchSpriteBytes"));
                    if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("BatchSpriteChanged"));
                    assets.Add(new(resource,data.Digest,data.Size));
                    if(visuals)thumbnails.Add(SpriteBatchVisualReview.DecodeThumbnail(data.Bytes,data.Size));
                }
                token.ThrowIfCancellationRequested();
                return new(SpriteBatchLayout.Build(scene,request,assets.ToArray()),thumbnails.ToArray());
            }
            catch
            {
                foreach(var bitmap in thumbnails)bitmap.Dispose();
                throw;
            }
        }
        async Task<SpriteBatchSelectionCard> InspectSelected(ProjectResourceEntry resource,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(!ScopeValid()||resource.Kind!=ProjectResourceKind.Sprite)
                throw new InvalidDataException(EditorLocalization.Get("BatchSpriteChanged"));
            var data=await SceneSpriteSwap.ReadTargetAsync(root,resource);
            token.ThrowIfCancellationRequested();
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("BatchSpriteChanged"));
            return new(new(resource,data.Digest,data.Size),SpriteBatchVisualReview.DecodeThumbnail(data.Bytes,data.Size));
        }
        _confirming = true;
        bool suspendMain = owner != this && !owner.IsDialog && IsEnabled;
        if (suspendMain) IsEnabled = false;
        try
        {
            var entries = await Task.Run(() => ProjectResourceCatalog.Scan(root).Entries.Where(e => e.Kind == ProjectResourceKind.Sprite).ToArray());
            if (!ScopeValid()) return;
            var review = await new SpriteBatchLayoutWindow(entry,entries,center.Value.PositionX,center.Value.PositionY,(request,token)=>Inspect(request,token,true),InspectSelected,CurrentSpriteBatchTemplates(project.ProjectId))
                .ShowDialog<SpriteBatchReview?>(owner);
            if (review is null) return;
            using var current=await Inspect(review.Request,CancellationToken.None,false);
            if(!ScopeValid()||!review.Rows.SequenceEqual(current.Plan.Rows))
            { SetStatus(EditorLocalization.Get("BatchSpriteChanged"), warning: true); return; }
            var created=SpriteBatchLayout.Create(current.Plan);
            if (created.Length == 0) return;
            var all=scene.Entities.Concat(created).ToArray();
            ProjectService.ValidateLinkedPrefabScene(all);
            RememberScene();
            _currentScene=scene with{Entities=all};
            // Revalidate the actual images before rendering new roots, never reuse stale cached bytes.
            SceneCanvas.Children.Clear(); ClearSpriteCache();
            RefreshHierarchy(selectionIds: created.Select(entity => entity.Id).ToArray());
            SetStatus(EditorLocalization.Format("BatchSpriteDone", created.Length));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("BatchSpriteTitle"), error); }
        finally { _confirming = false; if (suspendMain) IsEnabled = true; }
    }
}
