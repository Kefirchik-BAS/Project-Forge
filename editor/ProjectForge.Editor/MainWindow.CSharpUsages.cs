using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _bindingUsagesBusy;

    /// <summary>Open exact references without loading user code. Cross-scene navigation requires a clean draft and rechecks the reviewed revision.</summary>
    private async void OnCSharpBindingUsagesClick(object? sender, RoutedEventArgs args)
    {
        if (_bindingUsagesBusy || _bindingBusy || _boundPreviewBusy || !CanUseResources() || _runtimeService is not null ||
            _currentProject is not { } project || _currentScene is not { } active || SelectedIds().Length != 1 ||
            _selectedEntityId is not Guid origin || active.Entities.SingleOrDefault(e => e.Id == origin) is not { } entity ||
            SceneCSharpBehaviour.Read(entity) is not { } binding) return;
        _bindingUsagesBusy = true;
        try
        {
            bool Current() => ReferenceEquals(project, _currentProject) && ReferenceEquals(active, _currentScene) &&
                _selectedEntityId == origin && SelectedIds().Length == 1 && CanUseResources() && _runtimeService is null;
            var usages = await Task.Run(async () => CSharpBindingUsages.Collect(await _projectService.LoadSceneCatalogAsync(project, active), active.SceneId, binding.ClassName));
            if (!Current()) return;
            var choice = await new CSharpBindingUsageWindow(binding.ClassName, usages, HasChanges).ShowDialog<CSharpBindingUsage?>(this);
            if (choice is null || !Current() || !usages.Contains(choice)) return;
            if (!choice.Current && !await SwitchSceneAsync(async () =>
            {
                var target = await _projectService.LoadSceneAsync(project, choice.SceneFile);
                if (!choice.Matches(target)) throw new InvalidDataException(EditorLocalization.Get("BoundUsageChanged"));
                return target;
            }, requireClean:true)) return;
            if (_currentScene is not { } scene || !choice.Matches(scene))
            { SetStatus(EditorLocalization.Get("BoundUsageChanged"), warning:true); return; }
            // Explicit navigation may clear local search filters, never visibility, locks, authored contents or bindings.
            if (!string.IsNullOrEmpty(SceneHierarchySearch.Text)) SceneHierarchySearch.Text = "";
            RefreshHierarchy(choice.EntityId);
            Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(scene,_currentScene) && _selectedEntityId == choice.EntityId && CSharpBindingPanel.IsEffectivelyVisible)
                    CSharpBindingPanel.BringIntoView(new Avalonia.Rect(0,0,1,32));
            }, DispatcherPriority.Loaded);
            SetStatus(EditorLocalization.Get("BoundUsageOpened"));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("BoundUsageTitle"), error); }
        finally { _bindingUsagesBusy = false; }
    }
}
