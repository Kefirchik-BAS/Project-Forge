using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private ResourceBrowserWindow? _floatingResourceBrowser;

    /// <summary>Prevent navigation during another modal action, drag, save or project transition.</summary>
    private bool CanUseResources() => _currentProject is not null && _layoutOpen && IsEnabled &&
        !_dragEntityId.HasValue && _marquee is null && !_switching && !_confirming && !_saving &&
        !OwnedWindows.Any(window => window.IsVisible && window.IsDialog);

    /// <summary>Reuse the floating catalog when present; otherwise retain the original modal selection workflow.</summary>
    private async void OnResourceBrowserClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseResources() || _currentProject is not { } project) return;
        if (_floatingResourceBrowser is not null) { ActivateFloatingResourceBrowser(); return; }
        if (_resourceDock is { } dock) { dock.FocusSearch(); return; }
        var chosen = await BuildResourceBrowser(project).ShowDialog<ProjectResourceEntry?>(this);
        if (chosen is not null && ReferenceEquals(project, _currentProject))
            await NavigateResourceAsync(project, chosen);
    }

    /// <summary>Raise the single project-owned window, restoring it if minimized.</summary>
    private void ActivateFloatingResourceBrowser()
    {
        if (_floatingResourceBrowser is not { } window) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>Close the project-owned catalog before replacing project state, and invalidate delayed callbacks.</summary>
    private void CloseFloatingResourceBrowser()
    {
        var window = _floatingResourceBrowser;
        _floatingResourceBrowser = null;
        window?.Close();
    }

    /// <summary>Open a movable, non-modal catalog that does not block authoring in the main editor.</summary>
    private void OnFloatingResourceBrowserClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseResources() || _currentProject is not { } project) return;
        if (_floatingResourceBrowser is not null) { ActivateFloatingResourceBrowser(); return; }
        if (_layout.ResourceTab)
            SetResourceTab(false);
        ResourceBrowserWindow? window = null;
        ForgeProjectManifest? Resolve() =>
            window is not null && ReferenceEquals(_floatingResourceBrowser, window) &&
            _currentProject is { } current && current.ProjectId == project.ProjectId &&
            string.Equals(current.ProjectFilePath, project.ProjectFilePath, StringComparison.Ordinal) ? current : null;
        window = BuildResourceBrowser(project, Resolve, entry => ActivateFloatingResourceAsync(window!, entry));
        _floatingResourceBrowser = window;
        window.Closed += (_, _) =>
        {
            if (!ReferenceEquals(_floatingResourceBrowser, window)) return;
            _resourceState = window.Browser.State;
            _floatingResourceBrowser = null;
        };
        window.Show(this);
    }

    /// <summary>Reveal sprites/prefabs without closing the browser; close it before scene changes or modal tools.</summary>
    private async void ActivateFloatingResourceAsync(ResourceBrowserWindow window, ProjectResourceEntry entry)
    {
        if (!ReferenceEquals(_floatingResourceBrowser, window) || !CanUseResources() ||
            _currentProject is not { } project) return;
        if (entry.Kind is not (ProjectResourceKind.Sprite or ProjectResourceKind.Prefab)) CloseFloatingResourceBrowser();
        await NavigateResourceAsync(project, entry);
    }

    /// <summary>Refresh current material IDs and scene names on the UI thread, then scan only metadata off-thread.</summary>
    private ResourceBrowserWindow BuildResourceBrowser(ForgeProjectManifest project,
        Func<ForgeProjectManifest?>? resolve = null, Action<ProjectResourceEntry>? activate = null)
    {
        resolve ??= () => ReferenceEquals(project, _currentProject) ? project : null;
        bool floating = activate is not null;
        var view = BuildResourceView(project, resolve, false, floating, floating ? _resourceState : null);
        return new ResourceBrowserWindow(view, activate, floating ? () =>
        {
            if (resolve() is not null && CanUseResources()) SetResourceTab(true, focus: true);
        } : null);
    }

    /// <summary>Use the same bounded inventory, live project identities and preview checks in all three views.</summary>
    private ResourceBrowserView BuildResourceView(ForgeProjectManifest project, Func<ForgeProjectManifest?> resolve,
        bool compact, bool floating, ResourceViewState? state)
    {
        var root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool CanOpen(ProjectResourceEntry entry)
        {
            if (resolve() is not { } current) return false;
            if (entry.Kind == ProjectResourceKind.Material)
                return entry.Identity is Guid material && current.Materials.Any(m => m.Id == material);
            return entry.Kind != ProjectResourceKind.Graph ||
                entry.Identity is Guid id && entry.RelativePath == ProjectService.SceneGraphRelative(id) &&
                _sceneRows.Count(row => row.Id == id) == 1;
        }
        Task<ProjectResourceSnapshot> Load()
        {
            if (resolve() is not { } currentProject) return Task.FromResult(new ProjectResourceSnapshot([], true));
            var sceneRows = _sceneRows.Select(row => _currentScene is { } current &&
                Path.GetFileName(current.SceneFilePath) == row.File ? row with { Name = current.Name, Id = current.SceneId } : row).ToArray();
            var materials = currentProject.Materials.Select(m => new ProjectResourceEntry(ProjectResourceKind.Material, m.Name,
                ProjectResourceCatalog.MaterialKey(m.Id), Identity: m.Id)).ToArray();
            return Task.Run(() =>
            {
                var scan = ProjectResourceCatalog.Scan(root);
                return WithSceneMetadata(scan, sceneRows, materials);
            });
        }
        var favorites = _resourceFavorites ??= ResourceFavorites.ForProject(project.ProjectId);
        var view = new ResourceBrowserView(Load, e => resolve() is not null && ProjectResourceCatalog.IsAvailable(root, e)
            ? LoadSpriteBitmap(e.RelativePath) : null, CanOpen, favorites, compact, floating, state);
        view.RenameResource = entry => RenameResourceAsync(view, resolve, entry);
        view.CopyResource = entry => CopyResourceAsync(view, resolve, entry);
        view.SwapSprite = entry => SwapSceneSpriteAsync(view, resolve, entry);
        view.AssignResource = entry => AssignResourceToSelectionAsync(view, resolve, entry);
        view.CreateSpriteBatch = entry => CreateSpriteBatchAsync(view, resolve, entry);
        view.HasObjectSelection = () => resolve() is not null && (_selectedEntityId.HasValue || _groupSelection.Length > 1);
        if(compact||floating)view.SelectUses=entry=>
        {
            if(resolve() is not null&&view.Selected==entry)SelectResourceUsers(entry);
        };
        view.UpdateScene(_currentScene);
        return view;
    }

    /// <summary>Index the frozen scene labels once per catalog load, keeping the first matching row even if damaged.</summary>
    private static ProjectResourceSnapshot WithSceneMetadata(ProjectResourceSnapshot scan,
        SceneCatalogRow[] rows, ProjectResourceEntry[] materials)
    {
        var byPath = new Dictionary<string, SceneCatalogRow>(rows.Length, StringComparer.Ordinal);
        var byId = new Dictionary<Guid, SceneCatalogRow>(rows.Length);
        SceneCatalogRow? withoutId = null;
        foreach (var row in rows)
        {
            byPath.TryAdd("Scenes/" + row.File, row);
            if (row.Id is Guid id) byId.TryAdd(id, row);
            else withoutId ??= row;
        }
        var files = scan.Entries.Select(e =>
        {
            if (e.Kind == ProjectResourceKind.Scene && byPath.TryGetValue(e.RelativePath, out var scene))
                return e with { Name = scene.Name ?? e.Name, Identity = scene.Id };
            if (e.Kind == ProjectResourceKind.Graph)
            {
                var graph = e.Identity is Guid id ? byId.GetValueOrDefault(id) : withoutId;
                if (graph?.Name is { Length: > 0 } name) return e with { Name = name };
            }
            return e;
        });
        return new ProjectResourceSnapshot(files.Concat(materials).OrderBy(e => e.Kind)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.RelativePath, StringComparer.Ordinal)
            .ToArray(), scan.Incomplete);
    }

    /// <summary>The same explicit rename dialog works in the dock, modal catalog and floating catalog.
    /// No history or unsaved scene may contain an unseen reference; reopen a saved project to clear scene history.</summary>
    private async Task RenameResourceAsync(ResourceBrowserView view, Func<ForgeProjectManifest?> resolve, ProjectResourceEntry entry)
    {
        if (view.Selected != entry || resolve() is not { } project || _currentScene is not { } scene ||
            TopLevel.GetTopLevel(view) is not Window owner || _confirming || _saving || _switching ||
            _dragEntityId.HasValue || _marquee is not null || _brushStroke is not null ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy ||
            OwnedWindows.Any(w => w.IsVisible && w.IsDialog && w != owner)) return;
        string? revision = _savedSceneRevision;
        bool ScopeValid() => ReferenceEquals(resolve(), project) && ReferenceEquals(_currentProject, project) &&
            ReferenceEquals(_currentScene, scene) && ReferenceEquals(_savedScene, scene) &&
            _savedSceneRevision == revision && !HasChanges && !_history.CanUndo && !_history.CanRedo &&
            !_saving && !_switching && _runtimeService is null && !_boundPreviewBusy && !_bindingBusy;
        Task<ResourceRenamePreview> Inspect(string stem) => ScopeValid()
            ? Task.Run(() => _projectService.InspectResourceRenameAsync(project, scene, revision, entry, stem))
            : Task.FromResult(new ResourceRenamePreview(entry.RelativePath,
                ProjectService.RenameDestination(entry, stem) ?? "", [], [EditorLocalization.Get("RenameCleanScene")], null));
        Task<bool> Apply(string stem, ResourceRenamePreview preview) => ScopeValid()
            ? Task.Run(() => _projectService.ApplyResourceRenameAsync(project, scene, revision, entry, stem, preview,
                async () => await Dispatcher.UIThread.InvokeAsync(ScopeValid)))
            : Task.FromResult(false);
        _confirming = true;
        bool suspendMain = owner != this && !owner.IsDialog && IsEnabled;
        if (suspendMain) IsEnabled = false;
        string? renamed;
        try { renamed = await new ResourceRenameWindow(entry, Inspect, Apply).ShowDialog<string?>(owner); }
        catch (Exception error) { ReportError(EditorLocalization.Get("RenameTitle"), error); return; }
        finally { _confirming = false; if (suspendMain) IsEnabled = true; }
        if (renamed is null || !ReferenceEquals(resolve(), project)) return;
        bool bookmarkSaved = _resourceFavorites?.Rename(entry.RelativePath, renamed) ?? true;
        if (entry.Kind == ProjectResourceKind.Sprite)
        {
            SceneCanvas.Children.Clear(); ClearSpriteCache(); RefreshSpriteAssets(renamed); RenderScene();
        }
        await view.LocateAsync(entry.Kind, renamed);
        SetStatus(EditorLocalization.Format(bookmarkSaved ? "RenameComplete" : "RenameCompleteBookmark", renamed));
    }

    /// <summary>Copy one asset through the same explicit preview dialog. Existing references, dirty
    /// scene and history need not be discarded because the source file is never moved.</summary>
    private async Task CopyResourceAsync(ResourceBrowserView view, Func<ForgeProjectManifest?> resolve, ProjectResourceEntry entry)
    {
        if (view.Selected != entry || resolve() is not { } project || _currentScene is not { } scene ||
            TopLevel.GetTopLevel(view) is not Window owner || _confirming || _saving || _switching ||
            _dragEntityId.HasValue || _marquee is not null || _brushStroke is not null ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy ||
            OwnedWindows.Any(w => w.IsVisible && w.IsDialog && w != owner)) return;
        bool ScopeValid() => ReferenceEquals(resolve(), project) && ReferenceEquals(_currentProject, project) &&
            ReferenceEquals(_currentScene, scene) && !_saving && !_switching &&
            _runtimeService is null && !_boundPreviewBusy && !_bindingBusy;
        Task<ResourceRenamePreview> Inspect(string stem) => ScopeValid()
            ? Task.Run(() => _projectService.InspectResourceCopyAsync(project, entry, stem))
            : Task.FromResult(new ResourceRenamePreview(entry.RelativePath,
                ProjectService.RenameDestination(entry, stem) ?? "", [], [EditorLocalization.Get("CopyResourceChanged")], null));
        Task<bool> Apply(string stem, ResourceRenamePreview preview) => ScopeValid()
            ? Task.Run(() => _projectService.ApplyResourceCopyAsync(project, entry, stem, preview,
                async () => await Dispatcher.UIThread.InvokeAsync(ScopeValid)))
            : Task.FromResult(false);
        _confirming = true;
        bool suspendMain = owner != this && !owner.IsDialog && IsEnabled;
        if (suspendMain) IsEnabled = false;
        string? copied;
        try { copied = await new ResourceRenameWindow(entry, Inspect, Apply, copy: true).ShowDialog<string?>(owner); }
        catch (Exception error) { ReportError(EditorLocalization.Get("CopyResourceTitle"), error); return; }
        finally { _confirming = false; if (suspendMain) IsEnabled = true; }
        if (copied is null || !ReferenceEquals(resolve(), project)) return;
        if (entry.Kind == ProjectResourceKind.Sprite)
            RefreshSpriteAssets(copied);
        await view.LocateAsync(entry.Kind, copied);
        SetStatus(EditorLocalization.Format("CopyResourceDone", copied));
    }

    /// <summary>Review safe replacements in the exact active scene, then record one authoring edit without moving files.</summary>
    private async Task SwapSceneSpriteAsync(ResourceBrowserView view, Func<ForgeProjectManifest?> resolve, ProjectResourceEntry entry)
    {
        if (entry.Kind != ProjectResourceKind.Sprite || view.Selected != entry || resolve() is not { } project ||
            _currentScene is not { } scene || TopLevel.GetTopLevel(view) is not Window owner ||
            _confirming || _saving || _switching || _dragEntityId.HasValue || _marquee is not null ||
            _brushStroke is not null || _runtimeService is not null || _boundPreviewBusy || _bindingBusy ||
            OwnedWindows.Any(w => w.IsVisible && w.IsDialog && w != owner)) return;
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        if (!ProjectResourceCatalog.IsAvailable(root, entry)) { SetStatus(EditorLocalization.Get("SpriteSwapUnavailable")); return; }
        var fixedIds = _fixedObjects.ToHashSet(); var hiddenIds = _hiddenObjects.ToHashSet();
        bool ScopeValid() => ReferenceEquals(resolve(), project) && ReferenceEquals(_currentProject, project) &&
            ReferenceEquals(_currentScene, scene) && view.Selected == entry && _fixedObjects.SetEquals(fixedIds) &&
            _hiddenObjects.SetEquals(hiddenIds) && !_saving && !_switching && _runtimeService is null &&
            !_boundPreviewBusy && !_bindingBusy;
        async Task<SpriteSwapReview> Inspect(ProjectResourceEntry target,bool includeAnimation)
        {
            if (target.RelativePath == entry.RelativePath || !ScopeValid())
                throw new InvalidOperationException(EditorLocalization.Get("SpriteSwapChanged"));
            var data = await SceneSpriteSwap.ReadTargetAsync(root, target);
            if (!ScopeValid()) throw new InvalidOperationException(EditorLocalization.Get("SpriteSwapChanged"));
            return new(target, data.Digest, data.Size, data.Bytes,
                SceneSpriteSwap.Rows(scene, entry.RelativePath, data.Size, fixedIds, hiddenIds,includeAnimation),includeAnimation);
        }
        _confirming = true;
        bool suspendMain = owner != this && !owner.IsDialog && IsEnabled;
        if (suspendMain) IsEnabled = false;
        try
        {
            var targets = await Task.Run(() => ProjectResourceCatalog.Scan(root).Entries.Where(e => e.Kind == ProjectResourceKind.Sprite &&
                e.RelativePath != entry.RelativePath).ToArray());
            if (!ScopeValid()) return;
            var review = await new SpriteSwapWindow(entry, view.Preview.Source, targets, Inspect).ShowDialog<SpriteSwapReview?>(owner);
            if (review is null) return;
            // Delayed modal completion must not bless another source, target or scene snapshot.
            if (!ScopeValid() || !ProjectResourceCatalog.IsAvailable(root, entry))
            { SetStatus(EditorLocalization.Get("SpriteSwapChanged"), warning: true); return; }
            var current = await Inspect(review.Target,review.IncludeAnimation);
            if (!ScopeValid() || current.Digest != review.Digest || current.Size != review.Size ||
                !current.Rows.SequenceEqual(review.Rows) || !current.CanApply)
            { SetStatus(EditorLocalization.Get("SpriteSwapChanged"), warning: true); return; }
            var next = SceneSpriteSwap.Apply(scene, entry.RelativePath, current);
            if (ReferenceEquals(next, scene)) return;
            var selected = SelectedIds();
            RememberScene();
            _currentScene = next;
            SceneCanvas.Children.Clear(); ClearSpriteCache();
            RefreshHierarchy(preserveFilter: true, selectionIds: selected);
            SetStatus(current.IncludeAnimation?EditorLocalization.Format("SpriteSwapAnimationDone",
                current.Rows.Count(row=>row.Eligible&&row.ClipId is null),current.Rows.Count(row=>row.Eligible&&row.ClipId.HasValue)):
                EditorLocalization.Format("SpriteSwapDone",current.Rows.Count(row=>row.Eligible)));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SpriteSwapTitle"), error); }
        finally { _confirming = false; if (suspendMain) IsEnabled = true; }
    }

    /// <summary>Make the chosen specialized list visible without changing authored scene content.</summary>
    private void RevealResourceList(Control list)
    {
        var panels = CapturePanels();
        if (_focusScene || !panels.Hierarchy) ApplyPanelProfile(panels with { Hierarchy = true });
        if (_leftRailMode is not (LeftRailMode.All or LeftRailMode.Assets))
        {
            if (!SetLeftRailMode(LeftRailMode.Assets)) return;
            var project = _currentProject;
            foreach (var expander in list.GetLogicalAncestors().OfType<Expander>()) expander.IsExpanded = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(project, _currentProject) && _leftRailMode == LeftRailMode.Assets && list.IsEffectivelyVisible)
                { list.BringIntoView(); list.Focus(); }
            }, DispatcherPriority.Loaded);
            return;
        }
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
