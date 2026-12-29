using Avalonia.Interactivity;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _spriteAuditBusy;

    /// <summary>Audit live and saved scenes once; explicit typed navigation never edits or writes the resource.</summary>
    private async void OnSpriteAuditClick(object? sender, RoutedEventArgs args) => await ShowSpriteAuditAsync();

    /// <summary>Reuse the ordinary typed audit. Export issues supply only one validated path and never prompt to save/discard.</summary>
    private async Task ShowSpriteAuditAsync(string? exactExportPath = null)
    {
        if (_spriteAuditBusy || _currentProject is not { } project || _currentScene is not { } active ||
            _switching || _saving || _confirming || _dragEntityId.HasValue || _runtimeService is not null) return;
        _spriteAuditBusy = true;
        try
        {
            var entries = await Task.Run(() => _projectService.InspectSpriteAssetsAsync(project, active,
                includeNavigation:true, exactExportPath:exactExportPath));
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
            bool exportScope = exactExportPath is not null;
            if (exportScope && entries.Length != 1)
            { SetStatus(EditorLocalization.Get("SpriteUsageChanged"),warning:true); return; }
            var usage = await new AssetAuditWindow(entries,AssetAuditKind.Sprite,navigateSprite:true,
                exportScope:exportScope,activeOnlyScene:exportScope&&HasChanges?active.SceneId:null).ShowDialog<SpriteAssetUsage?>(this);
            if (usage is null || !ReferenceEquals(project,_currentProject) || !ReferenceEquals(active,_currentScene)) return;
            if (exportScope)
            {
                if (usage.Path.Replace('\\','/') != exactExportPath) return;
                await ProjectService.VerifyProjectRevisionAsync(project);
                if (!ReferenceEquals(project,_currentProject) || !ReferenceEquals(active,_currentScene)) return;
                if (usage.SceneId != active.SceneId && HasChanges)
                { SetStatus(EditorLocalization.Get("InspectCrossSceneDirty")); return; }
            }
            if (usage.SceneId != active.SceneId &&
                !await SwitchSceneAsync(async () =>
                {
                    if (exportScope) await ProjectService.VerifyProjectRevisionAsync(project);
                    var current = await _projectService.LoadSceneAsync(project,usage.SceneFile);
                    if (!usage.Matches(current) || (exportScope &&
                        (!ReferenceEquals(project,_currentProject) || !ReferenceEquals(active,_currentScene) || HasChanges)))
                        throw new InvalidDataException(EditorLocalization.Get("SpriteUsageChanged"));
                    return current;
                },requireClean:exportScope,preserveManagementSelectionOnFailure:exportScope)) return;
            if (_currentScene is not { } destination || !usage.Matches(destination))
            { SetStatus(EditorLocalization.Get("SpriteUsageChanged"),warning:true); return; }
            var entity = destination.Entities.Single(e=>e.Id==usage.EntityId);
            RefreshHierarchy(entity.Id);
            // Explicit navigation clears only local inspector filters, never authored data, locks or hidden flags.
            InspectorSearch.Text = "";
            InspectorFavoritesOnly.IsChecked = false;
            RefreshParameterMenu(entity);
            if (usage.ClipId is Guid clip)
            {
                _animationOwner = entity.Id; _animationClipId = clip;
                RefreshAnimationInspector(entity,usage.FrameIndex ?? -1);
            }
            string sectionKey = usage.ClipId.HasValue ? "HeadingAnimation" : "HeadingSpriteAssets";
            var section = InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>().SingleOrDefault(e=>e.Tag as string==sectionKey);
            if (section is not null) section.IsExpanded = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(destination,_currentScene) || _selectedEntityId!=entity.Id || !usage.Matches(destination)) return;
                if (section is not null && ForgeInspectorDock.IsVisible)
                {
                    section.IsExpanded=true;
                    section.BringIntoView(new Avalonia.Rect(0,0,1,32));
                    if (usage.FrameIndex is int index && index>=0 && index<AnimationFrameList.Items.Count && _animationClipId==usage.ClipId)
                        AnimationFrameList.ScrollIntoView(AnimationFrameList.Items[index]!);
                }
            },DispatcherPriority.Loaded);
            SetStatus(EditorLocalization.Get(ForgeInspectorDock.IsVisible?"SpriteUsageOpened":"SpriteUsageInspectorHidden"));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SpriteAudit"), error); }
        finally { _spriteAuditBusy = false; }
    }

    /// <summary>Audits saved graph references even if a referenced WAV prevents normal graph compilation.</summary>
    private async void OnAudioAuditClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming) return;
        try
        {
            var entries = await Task.Run(() => _projectService.InspectAudioAssetsAsync(project));
            if (!ReferenceEquals(project, _currentProject)) return;
            await new AssetAuditWindow(entries, audio: true).ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("AudioAudit"), error); }
    }

    /// <summary>Verify bounded project-local OBJ geometry and authored references on a background worker; never change resources.</summary>
    private async void OnMeshAuditClick(object? sender, RoutedEventArgs args)
    {
        if(_currentProject is not { } project||_switching||_saving||_confirming)return;
        try
        {
            var active=_currentScene;
            var entries=await Task.Run(()=>_projectService.InspectMeshAssetsAsync(project,active));
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(active,_currentScene))return;
            await new AssetAuditWindow(entries,AssetAuditKind.Mesh).ShowDialog(this);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("MeshAudit"),error);}
    }
}
