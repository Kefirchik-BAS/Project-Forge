using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Show the shared material currently assigned to the selected object.</summary>
    private void RefreshMaterialInspector(ForgeSceneEntity? entity)
    {
        Guid? id = entity is null ? null : SceneMaterials.Read(entity);
        var material = _currentProject?.Materials.FirstOrDefault(m => m.Id == id);
        MaterialCurrent.Text = material?.Name ?? EditorLocalization.Get("MaterialUnassigned");
        MaterialOpenInspector.IsEnabled = _currentProject is not null;
    }

    /// <summary>Edit the library or assign its selected material as one undoable scene change.</summary>
    private async void OnMaterialsClick(object? sender, RoutedEventArgs args) => await EditMaterialsAsync();

    /// <summary>Optionally select an existing library material while preserving the actual object assignment.</summary>
    private async Task EditMaterialsAsync(Guid? selected = null)
    {
        if (_currentProject is not { } project || _dragEntityId.HasValue || _switching || _saving || _confirming) return;
        var scene = _currentScene;
        var entity = scene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        bool canAssign = entity is not null && _groupSelection.Length <= 1 && !_fixedObjects.Contains(entity.Id);
        try
        {
            var result = await new MaterialLibraryWindow(project.Materials, canAssign,
                entity is null ? null : SceneMaterials.Read(entity), selected).ShowDialog<MaterialLibraryWindow.Result?>(this);
            if (result is null || !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene)) return;
            SceneMaterials.Validate(result.Materials);
            var nextProject = project with { Materials = result.Materials };
            var nextScene = scene is null ? null : SceneMaterials.Resolve(scene, result.Materials);
            if (nextScene is not null && entity is not null && canAssign && _selectedEntityId == entity.Id)
            {
                var current = nextScene.Entities.First(e => e.Id == entity.Id);
                var updated = result.Assign is Guid id
                    ? SceneMaterials.Assign(current, result.Materials.First(m => m.Id == id))
                    : result.Detach ? SceneMaterials.Detach(current) : current;
                if (updated != current && (result.Assign.HasValue || result.Detach && SceneMaterials.Read(current).HasValue))
                    nextScene = nextScene with { Entities = nextScene.Entities.Select(e => e.Id == current.Id ? updated : e).ToArray() };
            }
            if (!project.Materials.SequenceEqual(result.Materials))
            {
                await _projectService.SaveAsync(nextProject);
                _currentProject = nextProject;
            }
            if (nextScene is not null && !ReferenceEquals(scene, nextScene))
            {
                RememberScene(); _currentScene = nextScene; RefreshHierarchy(selectionIds: SelectedIds());
            }
            RefreshMaterialInspector(_currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
            SetStatus(EditorLocalization.Get("MaterialSaved"));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("MaterialsTitle"), error); }
    }
}
