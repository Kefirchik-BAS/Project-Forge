using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Expand selected material UUIDs to all matching objects in the current scene, including hidden, disabled and locked objects.</summary>
    private Guid[] MatchingMaterialIds()
    {
        if (_currentScene is not { } scene) return [];
        var selected = SelectedIds().ToHashSet();
        var materials = scene.Entities.Where(entity => selected.Contains(entity.Id))
            .Select(SceneMaterials.Read).OfType<Guid>().ToHashSet();
        if (materials.Count == 0) return [];
        // Stable references remain selectable even when their material is missing, for repair; unassigned objects never match.
        return scene.Entities.Where(entity => SceneMaterials.Read(entity) is Guid id && materials.Contains(id))
            .Select(entity => entity.Id).ToArray();
    }

    /// <summary>Navigate to objects sharing the selected material identities without altering scene data or lock/visibility flags.</summary>
    private bool SelectMatchingMaterialObjects()
    {
        if (_currentScene is null || _saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null)
            return false;
        var ids = MatchingMaterialIds();
        if (ids.Length == 0) return false;
        RefreshHierarchy(selectionIds: ids);
        SetStatus(EditorLocalization.Format("MaterialSelectMatchingStatus", ids.Length));
        return true;
    }

    /// <summary>Expose material-based navigation from the context menu and command palette.</summary>
    private void OnSelectMatchingMaterialClick(object? sender, RoutedEventArgs args) => SelectMatchingMaterialObjects();

    /// <summary>Show the shared material currently assigned to the selected object.</summary>
    private void RefreshMaterialInspector(ForgeSceneEntity? entity)
    {
        Guid? id = entity is null ? null : SceneMaterials.Read(entity);
        var material = _currentProject?.Materials.FirstOrDefault(m => m.Id == id);
        MaterialCurrent.Text = material?.Name ?? EditorLocalization.Get(id.HasValue ? "StudioMaterialMissing" : "MaterialUnassigned");
        StudioMaterialMatches.IsVisible = id.HasValue;
        StudioMaterialEmpty.IsVisible = material is null;
        StudioMaterialChip.Background = material is null ? null : Avalonia.Media.Brush.Parse(material.Tint);
        var details = material is null ? MaterialCurrent.Text : $"{material.Name} · {material.Tint} · {material.Opacity}%";
        Avalonia.Controls.ToolTip.SetTip(MaterialOpenInspector, details + "\n" + EditorLocalization.Get("MaterialHelp"));
        MaterialOpenInspector.IsEnabled = _currentProject is not null;
    }

    /// <summary>Open a bounded material-reference report including saved and unsaved snapshots, archives and prefab backups.</summary>
    private async void OnMaterialAuditClick(object? sender, RoutedEventArgs args) => await ShowMaterialAuditAsync();

    /// <summary>Keep the project and scene scope stable while scanning; never change authoring data.</summary>
    private async Task ShowMaterialAuditAsync()
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming || _dragEntityId.HasValue) return;
        try
        {
            var active = _currentScene;
            var entries = await Task.Run(() => _projectService.InspectMaterialsAsync(project, active));
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
            await new AssetAuditWindow(entries, AssetAuditKind.Material).ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("MaterialAudit"), error); }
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
            string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
            ProjectAudioAsset[] audioAssets;
            try { audioAssets = ProjectAudioAssets.List(directory); }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            { audioAssets = []; Console.Error.WriteLine("Material audio catalog unavailable: " + error.Message); }
            var result = await new MaterialLibraryWindow(project.Materials, canAssign,
                entity is null ? null : SceneMaterials.Read(entity), selected,
                canAssign && SceneBox2D.Read(entity!) is { Dynamic: true, IsTrigger: false }, audioAssets, directory,
                () => Task.Run(() => _projectService.InspectMaterialsAsync(project, scene))).ShowDialog<MaterialLibraryWindow.Result?>(this);
            if (result is null || !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene)) return;
            if ((result.Assign.HasValue || result.Detach || result.ApplyPhysics.HasValue) &&
                (entity is null || !canAssign || _groupSelection.Length > 1 || _selectedEntityId != entity.Id || _fixedObjects.Contains(entity.Id))) return;
            SceneMaterials.Validate(result.Materials);
            // Validate newly selected assets at commit, but preserve previously authored missing references for audit.
            var existingSounds = project.Materials.Where(m => m.Sound is not null).Select(m => m.Sound!.AssetPath).ToHashSet(StringComparer.Ordinal);
            foreach (var path in result.Materials.Where(m => m.Sound is not null).Select(m => m.Sound!.AssetPath).Distinct(StringComparer.Ordinal))
                if (!existingSounds.Contains(path)) _ = ProjectAudioAssets.ReadGraphClip(Path.GetDirectoryName(project.ProjectFilePath)!, path);
            var nextProject = project with { Materials = result.Materials };
            var nextScene = scene is null ? null : SceneMaterials.Resolve(scene, result.Materials);
            if (nextScene is not null && entity is not null && canAssign && _selectedEntityId == entity.Id)
            {
                var current = nextScene.Entities.First(e => e.Id == entity.Id);
                var updated = result.Assign is Guid id
                    ? SceneMaterials.Assign(current, result.Materials.First(m => m.Id == id))
                    : result.Detach ? SceneMaterials.Detach(current) :
                    result.ApplyPhysics is Guid physics ? SceneMaterials.ApplyPhysics(current, result.Materials.First(m => m.Id == physics)) : current;
                if (updated != current && (result.Assign.HasValue || result.ApplyPhysics.HasValue || result.Detach && SceneMaterials.Read(current).HasValue))
                    nextScene = nextScene with { Entities = nextScene.Entities.Select(e => e.Id == current.Id ? updated : e).ToArray() };
            }
            if (!project.Materials.SequenceEqual(result.Materials))
            {
                _currentProject = await ProjectService.SaveProjectRevisionAsync(project, nextProject);
            }
            if (nextScene is not null && !ReferenceEquals(scene, nextScene))
            {
                RememberScene(); _currentScene = nextScene; RefreshHierarchy(selectionIds: SelectedIds());
            }
            RefreshMaterialInspector(_currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
            SetStatus(EditorLocalization.Get(result.ApplyPhysics.HasValue ? "MaterialPhysicsApplied" : "MaterialSaved"));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("MaterialsTitle"), error); }
    }
}
