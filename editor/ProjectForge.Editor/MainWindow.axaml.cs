using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

/// <summary>
/// Coordinates the first usable editor shell, scene hierarchy and project file workflows.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ProjectService _projectService = new();
    private ForgeProjectManifest? _currentProject;
    private ForgeSceneManifest? _currentScene;
    private Guid? _selectedEntityId;

    /// <summary>
    /// Initializes the editor window and its initial project-less state.
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
        Log("Project Forge editor started.");
    }

    /// <summary>
    /// Prompts for a project name and parent folder, then creates the starter project.
    /// </summary>
    private async void OnNewProjectClick(object? sender, RoutedEventArgs e)
    {
        var projectName = ProjectNameInput.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(projectName))
        {
            SetStatus("Enter a project name first.");
            return;
        }

        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Choose where to create the project",
                AllowMultiple = false
            });

            var parent = folders.FirstOrDefault();
            if (parent is null)
            {
                return;
            }

            var project = await _projectService.CreateAsync(parent.Path.LocalPath, projectName);
            await ShowProjectAsync(project);
            Log($"Created project: {project.Name}");
        }
        catch (Exception exception)
        {
            ReportError("Could not create project", exception);
        }
    }

    /// <summary>
    /// Opens a .forgeproj manifest selected through the platform file picker.
    /// </summary>
    private async void OnOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open Forge project",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Forge project")
                    {
                        Patterns = ["*.forgeproj"]
                    }
                ]
            });

            var selected = files.FirstOrDefault();
            if (selected is null)
            {
                return;
            }

            var project = await _projectService.OpenAsync(selected.Path.LocalPath);
            await ShowProjectAsync(project);
            Log($"Opened project: {project.Name}");
        }
        catch (Exception exception)
        {
            ReportError("Could not open project", exception);
        }
    }

    /// <summary>
    /// Saves the active project manifest and its current scene document.
    /// </summary>
    private async void OnSaveProjectClick(object? sender, RoutedEventArgs e)
    {
        if (_currentProject is null || _currentScene is null)
        {
            SetStatus("There is no project to save.");
            return;
        }

        try
        {
            await _projectService.SaveAsync(_currentProject);
            await _projectService.SaveMainSceneAsync(_currentProject, _currentScene);
            SetStatus($"Saved {_currentProject.Name}");
            Log($"Saved project and scene: {_currentProject.ProjectFilePath}");
        }
        catch (Exception exception)
        {
            ReportError("Could not save project", exception);
        }
    }

    /// <summary>
    /// Returns the editor to its project-less welcome state.
    /// </summary>
    private void OnCloseProjectClick(object? sender, RoutedEventArgs e)
    {
        _currentProject = null;
        _currentScene = null;
        _selectedEntityId = null;
        WelcomePanel.IsVisible = true;
        ProjectWorkspace.IsVisible = false;
        ProjectNameText.Text = "No project open";
        ProjectPathText.Text = "Create a project or open an existing one.";
        ProjectFilesList.ItemsSource = Array.Empty<string>();
        RefreshHierarchy();
        SetStatus("Project closed.");
        Log("Project closed.");
    }

    /// <summary>
    /// Closes the desktop application.
    /// </summary>
    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Reports that runtime preview is not yet connected instead of pretending to launch a game.
    /// </summary>
    private void OnRunClick(object? sender, RoutedEventArgs e)
    {
        if (_currentProject is null)
        {
            SetStatus("Open a project before starting preview.");
            return;
        }

        SetStatus("Runtime preview is not connected yet.");
        Log("Preview requested. Engine runtime integration is the next milestone.");
    }

    /// <summary>
    /// Reports that there is no active runtime session to stop yet.
    /// </summary>
    private void OnStopClick(object? sender, RoutedEventArgs e)
    {
        SetStatus("No runtime session is active.");
    }

    /// <summary>
    /// Adds a new empty object to the active scene and selects it in the hierarchy.
    /// </summary>
    private void OnAddObjectClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null)
        {
            SetStatus("Open a project before adding scene objects.");
            return;
        }

        var entity = new ForgeSceneEntity
        {
            Id = Guid.NewGuid(),
            Name = $"Object {_currentScene.Entities.Length + 1}"
        };
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities.Append(entity).ToArray()
        };

        RefreshHierarchy(entity.Id);
        Log($"Added scene object: {entity.Name}");
        SetStatus($"Added {entity.Name}. Save the project to persist the change.");
    }

    /// <summary>
    /// Deletes the selected object and detaches its direct children from the removed parent.
    /// </summary>
    private void OnDeleteObjectClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || !_selectedEntityId.HasValue)
        {
            SetStatus("Select an object to delete.");
            return;
        }

        var removedId = _selectedEntityId.Value;
        var removed = _currentScene.Entities.FirstOrDefault(entity => entity.Id == removedId);
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities
                .Where(entity => entity.Id != removedId)
                .Select(entity => entity.ParentId == removedId ? entity with { ParentId = null } : entity)
                .ToArray()
        };

        _selectedEntityId = null;
        RefreshHierarchy();
        Log($"Deleted scene object: {removed?.Name ?? removedId.ToString()}");
        SetStatus("Object deleted. Save the project to persist the change.");
    }

    /// <summary>
    /// Applies the edited name to the selected scene object.
    /// </summary>
    private void OnApplyObjectNameClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || !_selectedEntityId.HasValue)
        {
            SetStatus("Select an object before editing its name.");
            return;
        }

        var newName = SelectedObjectNameInput.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(newName) || newName.Length > 128)
        {
            SetStatus("Object names must contain between 1 and 128 characters.");
            return;
        }

        var selectedId = _selectedEntityId.Value;
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities
                .Select(entity => entity.Id == selectedId ? entity with { Name = newName } : entity)
                .ToArray()
        };

        RefreshHierarchy(selectedId);
        Log($"Renamed scene object to: {newName}");
        SetStatus("Object name changed. Save the project to persist the change.");
    }

    /// <summary>
    /// Updates the inspector whenever the selected hierarchy object changes.
    /// </summary>
    private void OnHierarchySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (SceneHierarchyList.SelectedItem is not ForgeSceneEntity entity)
        {
            _selectedEntityId = null;
            SelectedObjectNameInput.Text = "";
            SelectedObjectNameInput.IsEnabled = false;
            ApplyObjectNameButton.IsEnabled = false;
            SelectedObjectIdText.Text = "Nothing selected";
            return;
        }

        _selectedEntityId = entity.Id;
        SelectedObjectNameInput.Text = entity.Name;
        SelectedObjectNameInput.IsEnabled = true;
        ApplyObjectNameButton.IsEnabled = true;
        SelectedObjectIdText.Text = entity.Id.ToString();
    }

    /// <summary>
    /// Loads the project's Main scene and switches the UI to the active project workspace.
    /// </summary>
    private async Task ShowProjectAsync(ForgeProjectManifest project)
    {
        var scene = await _projectService.LoadMainSceneAsync(project);
        _currentProject = project;
        _currentScene = scene;
        _selectedEntityId = null;
        WelcomePanel.IsVisible = false;
        ProjectWorkspace.IsVisible = true;
        ProjectNameText.Text = project.Name;
        ProjectPathText.Text = project.ProjectFilePath;
        SceneTitleText.Text = $"Scene: {scene.Name}";
        ProjectFilesList.ItemsSource = new[]
        {
            "Assets/",
            "Scenes/",
            "  Main.forgeScene",
            "Scripts/",
            "Settings/",
            "Project.forgeproj"
        };
        ProjectNameInput.Text = project.Name;
        RefreshHierarchy();
        SetStatus($"Project open: {project.Name}");
    }

    /// <summary>
    /// Refreshes the hierarchy list and optionally restores selection by stable entity identifier.
    /// </summary>
    private void RefreshHierarchy(Guid? selectedEntityId = null)
    {
        SceneHierarchyList.ItemsSource = _currentScene?.Entities ?? [];
        SceneHierarchyList.SelectedItem = selectedEntityId.HasValue
            ? _currentScene?.Entities.FirstOrDefault(entity => entity.Id == selectedEntityId.Value)
            : null;

        var objectCount = _currentScene?.Entities.Length ?? 0;
        SceneObjectCountText.Text = $"{objectCount} object(s)";
        if (_currentScene is not null)
        {
            SceneTitleText.Text = $"Scene: {_currentScene.Name} ({objectCount} objects)";
        }
    }

    /// <summary>
    /// Appends a timestamped message to the output panel.
    /// </summary>
    private void Log(string message)
    {
        OutputTextBox.Text += $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}";
    }

    /// <summary>
    /// Updates the editor status bar with the latest user-visible operation state.
    /// </summary>
    private void SetStatus(string message)
    {
        StatusText.Text = message;
    }

    /// <summary>
    /// Displays an operation failure in the status bar and output panel.
    /// </summary>
    private void ReportError(string operation, Exception exception)
    {
        SetStatus($"{operation}: {exception.Message}");
        Log($"ERROR — {operation}: {exception.Message}");
    }
}
