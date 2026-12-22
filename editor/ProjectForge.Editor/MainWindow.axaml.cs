using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

/// <summary>
/// Coordinates the first usable editor shell and its project file workflows.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ProjectService _projectService = new();
    private ForgeProjectManifest? _currentProject;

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
            ShowProject(project);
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
            ShowProject(project);
            Log($"Opened project: {project.Name}");
        }
        catch (Exception exception)
        {
            ReportError("Could not open project", exception);
        }
    }

    /// <summary>
    /// Saves the active project manifest without changing the project identity or scene data.
    /// </summary>
    private async void OnSaveProjectClick(object? sender, RoutedEventArgs e)
    {
        if (_currentProject is null)
        {
            SetStatus("There is no project to save.");
            return;
        }

        try
        {
            await _projectService.SaveAsync(_currentProject);
            SetStatus($"Saved {_currentProject.Name}");
            Log($"Saved project manifest: {_currentProject.ProjectFilePath}");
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
        WelcomePanel.IsVisible = true;
        ProjectWorkspace.IsVisible = false;
        ProjectNameText.Text = "No project open";
        ProjectPathText.Text = "Create a project or open an existing one.";
        ProjectFilesList.ItemsSource = Array.Empty<string>();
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
    /// Switches the workspace from the welcome screen to the active project view.
    /// </summary>
    private void ShowProject(ForgeProjectManifest project)
    {
        _currentProject = project;
        WelcomePanel.IsVisible = false;
        ProjectWorkspace.IsVisible = true;
        ProjectNameText.Text = project.Name;
        ProjectPathText.Text = project.ProjectFilePath;
        SceneTitleText.Text = $"Scene: {project.Name} / Main";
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
        SetStatus($"Project open: {project.Name}");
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
