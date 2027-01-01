using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _boundPreviewBusy, _bindingBusy;

    /// <summary>Show the authored class and draft/eligibility state without reading, compiling or running any source.</summary>
    private void RefreshCSharpBindingInspector(ForgeSceneEntity? entity)
    {
        bool selected = entity is not null && _currentProject is not null && _currentScene is not null;
        CSharpBindingPanel.IsVisible = selected;
        AttachCSharpScript.IsEnabled = OpenBoundCSharpSource.IsEnabled = OpenBoundCSharpSource.IsVisible = false;
        FindBoundCSharpUsages.IsVisible = FindBoundCSharpUsages.IsEnabled = false;
        CSharpBindingClass.Text = CSharpBindingState.Text = CSharpBindingParameters.Text = "";
        EditCSharpParameters.IsVisible = EditCSharpParameters.IsEnabled = false;
        ToggleCSharpGraphBridge.IsVisible = ToggleCSharpGraphBridge.IsEnabled = false;
        if (!selected || entity is null || _currentScene is not { } scene) return;
        var binding = SceneCSharpBehaviour.Read(entity);
        var savedEntity = _savedScene is { } saved && saved.SceneId == scene.SceneId ?
            saved.Entities.FirstOrDefault(item => item.Id == entity.Id) : null;
        var savedBinding = savedEntity is null ? null : SceneCSharpBehaviour.Read(savedEntity);
        bool changed = !SceneCSharpBehaviour.Equivalent(binding, savedBinding);
        bool eligible = SceneCSharpBehaviour.Eligible(scene, entity), locked = _fixedObjects.Contains(entity.Id);
        CSharpBindingClass.Text = binding?.ClassName ?? EditorLocalization.Get("BoundInspectorNone");
        string state = EditorLocalization.Get(binding.HasValue ? changed ? "BoundInspectorDraft" : "BoundInspectorSaved" :
            changed ? "BoundInspectorRemoved" : "BoundInspectorUnassigned");
        if (!eligible) state += " " + EditorLocalization.Get("BoundEligible");
        if (locked) state += " " + EditorLocalization.Get("BoundInspectorLocked");
        CSharpBindingState.Text = state;
        AttachCSharpScript.Content = EditorLocalization.Get(binding.HasValue ? "BoundInspectorChange" : "BoundAssign");
        AttachCSharpScript.IsEnabled = !locked && (binding.HasValue || eligible);
        OpenBoundCSharpSource.IsVisible = OpenBoundCSharpSource.IsEnabled = binding.HasValue;
        FindBoundCSharpUsages.IsVisible = FindBoundCSharpUsages.IsEnabled = binding.HasValue && SelectedIds().Length == 1;
        CSharpBindingParameters.Text = binding?.ParameterSummary ?? "";
        EditCSharpParameters.IsVisible = binding.HasValue;
        EditCSharpParameters.IsEnabled = binding.HasValue && eligible && !locked && SelectedIds().Length == 1;
        ToggleCSharpGraphBridge.IsVisible = binding.HasValue;
        ToggleCSharpGraphBridge.IsEnabled = EditCSharpParameters.IsEnabled;
        ToggleCSharpGraphBridge.Content = EditorLocalization.Get(binding is { GraphBridge: true } ? "BoundGraphBridgeOn" : "BoundGraphBridgeOff");
    }

    /// <summary>Open a matching saved source declaration when unambiguous; otherwise open the project Scripts list without guessing.</summary>
    private async void OnOpenBoundCSharpSourceClick(object? sender, RoutedEventArgs args)
    {
        if (_bindingBusy || _boundPreviewBusy || _runtimeService is not null || !CanUseResources() ||
            _currentProject is not { } project || _currentScene is not { } scene || SelectedIds().Length != 1 ||
            _selectedEntityId is not Guid id || scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity ||
            SceneCSharpBehaviour.Read(entity) is not { } binding) return;
        bool Current() => ReferenceEquals(_currentProject, project) && ReferenceEquals(_currentScene, scene) &&
            _selectedEntityId == id && SelectedIds().Length == 1 && !_dragEntityId.HasValue && !_switching && !_saving &&
            _runtimeService is null;
        _bindingBusy = true; _confirming = true;
        try
        {
            CSharpSourceSnapshot? exact = null;
            try
            {
                var sources = await Task.Run(() => ProjectService.ReadSavedCSharpSources(project));
                exact = CSharpBindingSourceNavigation.Resolve(binding.ClassName, sources);
                if (exact is not null && !ProjectService.ReadSavedCSharpSources(project).SequenceEqual(sources)) exact = null;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
                ArgumentException or InvalidOperationException or System.Text.RegularExpressions.RegexMatchTimeoutException)
            { exact = null; }
            if (!Current()) return;
            await new ProjectCodeWindow(project, exact?.Name, exact?.Text, bindingNavigation: true).ShowDialog(this);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException) { ReportError(EditorLocalization.Get("CodeTitle"), error); }
        finally { _confirming = false; _bindingBusy = false; }
    }

    /// <summary>Compile saved source metadata to populate the selected object's class picker. The draft stays undoable.</summary>
    private async void OnAttachCSharpClick(object? sender, RoutedEventArgs args)
    {
        if (_bindingBusy || _boundPreviewBusy || _runtimeService is not null || _currentProject is not { } project ||
            _currentScene is not { } scene || SelectedIds().Length != 1 || _selectedEntityId is not Guid id ||
            scene.Entities.FirstOrDefault(e => e.Id == id) is not { } entity || _fixedObjects.Contains(id) ||
            _dragEntityId.HasValue || _switching || _saving || _confirming) return;
        bool Current() => ReferenceEquals(_currentProject, project) && ReferenceEquals(_currentScene, scene) &&
            _selectedEntityId == entity.Id && SelectedIds().Length == 1 && !_fixedObjects.Contains(id) &&
            !_dragEntityId.HasValue && !_switching && !_saving && !_confirming && _runtimeService is null;
        _bindingBusy = true;
        try
        {
            SetStatus(EditorLocalization.Get("BoundChecking"));
            CSharpSourceSnapshot[] sources = [];
            CSharpCheckResult result;
            try
            {
                sources = ProjectService.ReadSavedCSharpSources(project);
                result = await CSharpSourceCheck.CheckAsync(sources, CancellationToken.None);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            { result = new(CSharpCheckStatus.InvalidSources, error.Message); }
            if (!Current()) return;
            var chosen = await new CSharpBindingWindow(scene, entity, result).ShowDialog<CSharpBindingWindow.Selection?>(this);
            if (chosen is null || !Current()) return;
            var existing = SceneCSharpBehaviour.Read(entity);
            if (chosen.ClassName == existing?.ClassName) return;
            if (existing is { GraphBridge: true } && await SceneUsesBridgeAsync(project, scene, id))
            { SetStatus(EditorLocalization.Get("BoundGraphBridgeReferenced")); return; }
            if (!Current()) return;
            SceneCSharpBehaviour? binding = chosen.ClassName is { } name ? new(name) : null;
            if (binding.HasValue && (!SceneCSharpBehaviour.Eligible(scene, entity) ||
                result.Behaviours is not { Complete: true } catalogue || !catalogue.Names.Contains(binding.Value.ClassName, StringComparer.Ordinal) ||
                !ProjectService.ReadSavedCSharpSources(project).SequenceEqual(sources)))
            { SetStatus(EditorLocalization.Get("BoundStale")); return; }
            var updated = SceneCSharpBehaviour.Write(entity, binding);
            RememberScene(); _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == id ? updated : e).ToArray() };
            RefreshHierarchy(id);
            SetStatus(EditorLocalization.Get("BoundApplied"));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        { SetStatus(error.Message); }
        finally { _bindingBusy = false; }
    }

    /// <summary>Ordinary F5 never silently ignores or opens authored C#; a separate per-run approval is required.</summary>
    private async Task StartBoundPreviewAsync(ForgeProjectManifest project, ForgeSceneManifest scene,Guid? launchSceneId=null)
    {
        if (_boundPreviewBusy || _runtimeService is not null) return;
        if (HasChanges) { SetStatus(EditorLocalization.Get("BoundSaveFirst")); return; }
        _boundPreviewBusy = true;
        RefreshFirstProjectGuideContext();
        bool Current() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            !HasChanges && !_switching && !_saving && !_confirming && _runtimeService is null;
        try
        {
            SetStatus(EditorLocalization.Get("BoundChecking"));
            var reviewed = await CSharpBoundProject.LoadAsync(project.ProjectFilePath);
            if (!Current() || reviewed.Project.SourceRevision != project.SourceRevision ||
                reviewed.Scenes.SingleOrDefault(level => level.SceneId == scene.SceneId)?.SourceRevision != _savedSceneRevision)
            { SetStatus(EditorLocalization.Get("BoundStale")); return; }
            var sources = ProjectService.ReadSavedCSharpSources(reviewed.Project);
            var prepared = await CSharpSourceCheck.CheckAsync(sources, CancellationToken.None, prepareTrial: true);
            if (!Current()) return;
            if (prepared.Status != CSharpCheckStatus.Success || prepared.TrialAssembly is not { } artifact || prepared.Behaviours is not { } catalogue)
            { SetStatus(EditorLocalization.Get("BoundNoClasses")); return; }
            reviewed.RequireCatalogue(catalogue);
            bool StillCurrent()
            {
                try { return Current() && ProjectService.ReadSavedCSharpSources(reviewed.Project).SequenceEqual(sources); }
                catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException) { return false; }
            }
            if (!StillCurrent()) { SetStatus(EditorLocalization.Get("BoundStale")); return; }
            // Keep the existing source trust and saved-draft checks for either preview entry point.
            var request = CSharpBoundGame.CreateRequest(reviewed, launchSceneId??scene.SceneId, ProjectService.CSharpSourceDigest(sources), artifact);
            await new CSharpBoundConsentWindow(reviewed, request, artifact, StillCurrent).ShowDialog(this);
            if (Current()) SetStatus(EditorLocalization.Get("BoundPreviewReady"));
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        { SetStatus(error.Message); }
        finally { _boundPreviewBusy = false; RefreshFirstProjectGuideContext(); }
    }
}
