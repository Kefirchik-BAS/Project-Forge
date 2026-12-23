using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercises real window callbacks in an isolated test build and temporary project.</summary>
    private async void RunSceneSmoke(object? sender, EventArgs args)
    {
        var root = Directory.CreateTempSubdirectory("ForgeSmoke");
        var result = 1;
        try
        {
            await Task.Delay(150);
            EditorLocalization.Apply("ru");
            var project = await _projectService.CreateAsync(root.FullName, "Smoke");
            await ShowProjectAsync(project);
            var initial = _currentScene!.Entities.Length;
            OnAddObjectClick(this, new RoutedEventArgs());
            var original = _selectedEntityId;
            if (!HasChanges || original is null || !UndoMenu.IsEnabled) throw new Exception("Add");
            DuplicateSelection();
            if (_currentScene.Entities.Length != initial + 2 || _selectedEntityId == original ||
                !_currentScene.Entities.Last().Name.EndsWith(" (копия)", StringComparison.Ordinal))
                throw new Exception("Duplicate");
            MoveHistory(false);
            if (_selectedEntityId != original || !RedoMenu.IsEnabled) throw new Exception("Undo");
            MoveHistory(true);
            if (!await SaveCurrentAsync() || HasChanges) throw new Exception("Save");
            OnDeleteObjectClick(this, new RoutedEventArgs());
            MoveHistory(false);
            if (HasChanges) throw new Exception("Saved snapshot");
            MoveHistory(true);
            var pending = CanLeaveAsync();
            await Task.Delay(150);
            if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                throw new Exception("Desktop lifetime missing");
            var prompt = desktop.Windows.Single(window => window != this);
            if (prompt.Title != "Несохранённые изменения") throw new Exception("Localization");
            prompt.Close();
            if (await pending || !HasChanges) throw new Exception("Cancel");
            await ShowProjectAsync(project);
            if (_currentScene.Entities.Length != initial + 2 || HasChanges || UndoMenu.IsEnabled)
                throw new Exception("Reload");
            result = 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); }
        finally
        {
            root.Delete(true);
            Environment.Exit(result);
        }
    }
}
