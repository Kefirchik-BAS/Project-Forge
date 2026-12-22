using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

/// <summary>
/// Coordinates the editor shell, editable scene hierarchy and basic 2D scene presentation.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ProjectService _projectService = new();
    private ForgeProjectManifest? _currentProject;
    private ForgeSceneManifest? _currentScene;
    private Guid? _selectedEntityId;
    private Guid? _dragEntityId;
    private Point _dragStartPointer;
    private ForgeTransform2D _dragStartTransform = ForgeTransform2D.Default;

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
        _dragEntityId = null;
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
    /// Adds a new empty object with a default 2D transform to the active scene.
    /// </summary>
    private void OnAddObjectClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null)
        {
            SetStatus("Open a project before adding scene objects.");
            return;
        }

        var objectIndex = _currentScene.Entities.Length;
        var defaultTransform = new ForgeTransform2D(
            (objectIndex % 4) * 96 - 144,
            (objectIndex / 4) * 72 - 72,
            0,
            1,
            1);
        var entity = ForgeSceneTransform2D.Write(new ForgeSceneEntity
        {
            Id = Guid.NewGuid(),
            Name = $"Object {objectIndex + 1}"
        }, defaultTransform);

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
        _dragEntityId = null;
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
    /// Toggles the enabled state of the selected scene object.
    /// </summary>
    private void OnObjectEnabledClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || !_selectedEntityId.HasValue)
        {
            return;
        }

        var selectedId = _selectedEntityId.Value;
        var enabled = ObjectEnabledInput.IsChecked ?? true;
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities
                .Select(entity => entity.Id == selectedId ? entity with { Enabled = enabled } : entity)
                .ToArray()
        };

        RenderScene();
        Log($"Object {(enabled ? "enabled" : "disabled")}: {selectedId}");
        SetStatus("Object state changed. Save the project to persist the change.");
    }

    /// <summary>
    /// Parses and applies the inspector's position, rotation and scale values to the selected object.
    /// </summary>
    private void OnApplyTransformClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || !_selectedEntityId.HasValue)
        {
            SetStatus("Select an object before editing its transform.");
            return;
        }

        if (!TryReadTransformInputs(out var transform))
        {
            SetStatus("Enter valid numeric transform values. Scale must be greater than zero and at most 10.");
            return;
        }

        var selectedId = _selectedEntityId.Value;
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities
                .Select(entity => entity.Id == selectedId
                    ? ForgeSceneTransform2D.Write(entity, transform)
                    : entity)
                .ToArray()
        };

        RefreshHierarchy(selectedId);
        Log($"Updated 2D transform for object {selectedId}.");
        SetStatus("Transform updated. Save the project to persist the change.");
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
            ObjectEnabledInput.IsEnabled = false;
            ObjectEnabledInput.IsChecked = true;
            SelectedObjectIdText.Text = "Nothing selected";
            SetTransformInspectorEnabled(false);
            RenderScene();
            return;
        }

        _selectedEntityId = entity.Id;
        SelectedObjectNameInput.Text = entity.Name;
        SelectedObjectNameInput.IsEnabled = true;
        ApplyObjectNameButton.IsEnabled = true;
        ObjectEnabledInput.IsEnabled = true;
        ObjectEnabledInput.IsChecked = entity.Enabled;
        SelectedObjectIdText.Text = entity.Id.ToString();
        UpdateTransformInspector(ForgeSceneTransform2D.Read(entity));
        RenderScene();
    }

    /// <summary>
    /// Selects and begins dragging the scene object represented by a clicked viewport marker.
    /// </summary>
    private void OnSceneMarkerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border marker ||
            marker.Tag is not Guid entityId ||
            _currentScene is null ||
            !e.GetCurrentPoint(SceneCanvas).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var entity = _currentScene.Entities.FirstOrDefault(candidate => candidate.Id == entityId);
        if (entity is null)
        {
            return;
        }

        SceneHierarchyList.SelectedItem = entity;
        _dragEntityId = entityId;
        _dragStartPointer = e.GetPosition(SceneCanvas);
        _dragStartTransform = ForgeSceneTransform2D.Read(entity);
        e.Pointer.Capture(SceneCanvas);
        e.Handled = true;
    }

    /// <summary>
    /// Clears the current object selection when the user clicks empty viewport space.
    /// </summary>
    private void OnSceneCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        SceneHierarchyList.SelectedItem = null;
        e.Handled = true;
    }

    /// <summary>
    /// Moves the currently dragged object while preserving its original transform as the drag baseline.
    /// </summary>
    private void OnSceneCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_dragEntityId.HasValue || _currentScene is null)
        {
            return;
        }

        var pointer = e.GetPosition(SceneCanvas);
        var delta = pointer - _dragStartPointer;
        var transform = _dragStartTransform with
        {
            PositionX = Math.Clamp(_dragStartTransform.PositionX + delta.X, -10000, 10000),
            PositionY = Math.Clamp(_dragStartTransform.PositionY + delta.Y, -10000, 10000)
        };
        var draggedId = _dragEntityId.Value;
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities
                .Select(entity => entity.Id == draggedId
                    ? ForgeSceneTransform2D.Write(entity, transform)
                    : entity)
                .ToArray()
        };

        UpdateTransformInspector(transform);
        RenderScene();
        SetStatus("Object moved. Save the project to persist the change.");
        e.Handled = true;
    }

    /// <summary>
    /// Ends the active viewport drag and releases pointer capture.
    /// </summary>
    private void OnSceneCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_dragEntityId.HasValue)
        {
            return;
        }

        _dragEntityId = null;
        e.Pointer.Capture(null);
        SetStatus("Object position updated. Save the project to persist the change.");
        e.Handled = true;
    }

    /// <summary>
    /// Re-renders scene markers after the viewport receives a new size.
    /// </summary>
    private void OnSceneCanvasSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        RenderScene();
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

        RenderScene();
    }

    /// <summary>
    /// Parses the inspector values using invariant decimal notation and enforces safe transform bounds.
    /// </summary>
    private bool TryReadTransformInputs(out ForgeTransform2D transform)
    {
        transform = ForgeTransform2D.Default;
        if (!double.TryParse(TransformXInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(TransformYInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
            !double.TryParse(TransformRotationInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var rotation) ||
            !double.TryParse(TransformScaleXInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var scaleX) ||
            !double.TryParse(TransformScaleYInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var scaleY))
        {
            return false;
        }

        if (!double.IsFinite(x) || !double.IsFinite(y) || Math.Abs(x) > 10000 || Math.Abs(y) > 10000 ||
            !double.IsFinite(rotation) || !double.IsFinite(scaleX) || !double.IsFinite(scaleY) ||
            scaleX <= 0 || scaleY <= 0 || scaleX > 10 || scaleY > 10)
        {
            return false;
        }

        transform = new ForgeTransform2D(x, y, rotation, scaleX, scaleY);
        return true;
    }

    /// <summary>
    /// Updates the inspector transform fields and their enabled state for the current selection.
    /// </summary>
    private void UpdateTransformInspector(ForgeTransform2D transform)
    {
        TransformXInput.Text = transform.PositionX.ToString("0.##", CultureInfo.InvariantCulture);
        TransformYInput.Text = transform.PositionY.ToString("0.##", CultureInfo.InvariantCulture);
        TransformRotationInput.Text = transform.RotationDegrees.ToString("0.##", CultureInfo.InvariantCulture);
        TransformScaleXInput.Text = transform.ScaleX.ToString("0.##", CultureInfo.InvariantCulture);
        TransformScaleYInput.Text = transform.ScaleY.ToString("0.##", CultureInfo.InvariantCulture);
        SetTransformInspectorEnabled(true);
    }

    /// <summary>
    /// Enables or disables all transform inputs as one inspector group.
    /// </summary>
    private void SetTransformInspectorEnabled(bool enabled)
    {
        TransformXInput.IsEnabled = enabled;
        TransformYInput.IsEnabled = enabled;
        TransformRotationInput.IsEnabled = enabled;
        TransformScaleXInput.IsEnabled = enabled;
        TransformScaleYInput.IsEnabled = enabled;
        ApplyTransformButton.IsEnabled = enabled;
    }

    /// <summary>
    /// Draws scene objects as transformable markers around the viewport origin.
    /// </summary>
    private void RenderScene()
    {
        SceneCanvas.Children.Clear();
        var entities = _currentScene?.Entities ?? [];
        SceneEmptyText.IsVisible = entities.Length == 0;
        if (_currentScene is null || SceneCanvas.Bounds.Width <= 0 || SceneCanvas.Bounds.Height <= 0)
        {
            return;
        }

        foreach (var entity in entities)
        {
            var transform = ForgeSceneTransform2D.Read(entity);
            var markerWidth = Math.Clamp(64 * transform.ScaleX, 16, 320);
            var markerHeight = Math.Clamp(36 * transform.ScaleY, 16, 320);
            var selected = entity.Id == _selectedEntityId;
            var marker = new Border
            {
                Width = markerWidth,
                Height = markerHeight,
                Background = new SolidColorBrush(Color.Parse(!entity.Enabled ? "#3A4652" : selected ? "#B56B2C" : "#28617E")),
                BorderBrush = new SolidColorBrush(Color.Parse(!entity.Enabled ? "#7C8B99" : selected ? "#FFD18A" : "#72B7E8")),
                Opacity = entity.Enabled ? 1.0 : 0.55,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(5),
                RenderTransform = new RotateTransform(transform.RotationDegrees),
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                Tag = entity.Id,
                Child = new TextBlock
                {
                    Text = entity.Name,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.Parse("#FFFFFF")),
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    Margin = new Thickness(3)
                }
            };

            marker.PointerPressed += OnSceneMarkerPointerPressed;
            Canvas.SetLeft(marker, SceneCanvas.Bounds.Width / 2 + transform.PositionX - markerWidth / 2);
            Canvas.SetTop(marker, SceneCanvas.Bounds.Height / 2 + transform.PositionY - markerHeight / 2);
            SceneCanvas.Children.Add(marker);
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
