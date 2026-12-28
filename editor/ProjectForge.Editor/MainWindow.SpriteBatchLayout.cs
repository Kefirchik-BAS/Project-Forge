using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a separate reviewed creation workflow, without altering the source selection or any existing object.</summary>
    private async Task CreateSpriteBatchAsync(ResourceBrowserView view, Func<ForgeProjectManifest?> resolve, ProjectResourceEntry entry)
    {
        if (entry.Kind != ProjectResourceKind.Sprite || view.Selected != entry || resolve() is not { } project ||
            _currentScene is not { } scene || TopLevel.GetTopLevel(view) is not Window owner ||
            _confirming || _switching || _saving || _dragEntityId.HasValue || _marquee is not null || _hierarchyDrag is not null ||
            _isPanning || _placementAsset is not null || _spritePickerMode || _eraseOperation is not null || _dockPointer is not null ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _importingSprites ||
            OwnedWindows.Any(w => w.IsVisible && w.IsDialog && w != owner)) return;
        var center = PlacementTransform(new Point(SceneCanvas.Bounds.Width / 2, SceneCanvas.Bounds.Height / 2), false);
        if (center is null) return;
        var priorIds = SelectedIds().ToHashSet();
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid() => ReferenceEquals(resolve(), project) && ReferenceEquals(project, _currentProject) &&
            ReferenceEquals(scene, _currentScene) && view.Selected == entry && priorIds.SetEquals(SelectedIds()) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && !_spritePickerMode && _eraseOperation is null && _dockPointer is null &&
            _runtimeService is null && !_boundPreviewBusy && !_bindingBusy && !_importingSprites;
        async Task<SpriteBatchReview> Inspect(SpriteBatchRequest request, CancellationToken token)
        {
            if (!ScopeValid() || !SpriteBatchLayout.Valid(request))
                throw new InvalidDataException(EditorLocalization.Get("BatchSpriteChanged"));
            var assets = new List<SpriteBatchAsset>();
            long bytes = 0;
            foreach (var resource in request.Entries)
            {
                token.ThrowIfCancellationRequested();
                var data = await SceneSpriteSwap.ReadTargetAsync(root, resource);
                if ((bytes += data.Bytes.Length) > SpriteBatchLayout.ByteLimit)
                    throw new InvalidDataException(EditorLocalization.Get("BatchSpriteBytes"));
                if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("BatchSpriteChanged"));
                assets.Add(new(resource, data.Digest, data.Size));
            }
            token.ThrowIfCancellationRequested();
            return SpriteBatchLayout.Build(scene, request, assets.ToArray());
        }
        _confirming = true;
        bool suspendMain = owner != this && !owner.IsDialog && IsEnabled;
        if (suspendMain) IsEnabled = false;
        try
        {
            var entries = await Task.Run(() => ProjectResourceCatalog.Scan(root).Entries.Where(e => e.Kind == ProjectResourceKind.Sprite).ToArray());
            if (!ScopeValid()) return;
            var review = await new SpriteBatchLayoutWindow(entry, entries, center.Value.PositionX, center.Value.PositionY, Inspect)
                .ShowDialog<SpriteBatchReview?>(owner);
            if (review is null) return;
            var current = await Inspect(review.Request, CancellationToken.None);
            if (!ScopeValid() || !review.Rows.SequenceEqual(current.Rows))
            { SetStatus(EditorLocalization.Get("BatchSpriteChanged"), warning: true); return; }
            var created = SpriteBatchLayout.Create(current);
            if (created.Length == 0) return;
            RememberScene();
            _currentScene = scene with { Entities = scene.Entities.Concat(created).ToArray() };
            // Revalidate the actual images before rendering new roots, never reuse stale cached bytes.
            SceneCanvas.Children.Clear(); ClearSpriteCache();
            RefreshHierarchy(selectionIds: created.Select(entity => entity.Id).ToArray());
            SetStatus(EditorLocalization.Format("BatchSpriteDone", created.Length));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("BatchSpriteTitle"), error); }
        finally { _confirming = false; if (suspendMain) IsEnabled = true; }
    }
}
