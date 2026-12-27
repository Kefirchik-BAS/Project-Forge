using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _importingSprites;

    /// <summary>Preserves the existing toolbar action: import one image and assign it to the active object.</summary>
    private async void OnImportSpriteClick(object? sender, RoutedEventArgs e) => await ImportSpritesAsync(assign: true);

    /// <summary>Imports multiple images into the project library without touching the scene or history.</summary>
    private async void OnImportLibraryClick(object? sender, RoutedEventArgs e) => await ImportSpritesAsync(assign: false);

    /// <summary>Captures the owning project before the picker and never applies results to a different scene.</summary>
    private async Task ImportSpritesAsync(bool assign)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _importingSprites ||
            _switching || _confirming || _saving) return;
        if (assign && _groupSelection.Length > 1)
        {
            SetStatus(EditorLocalization.Get("GroupSingleOnly"));
            return;
        }
        var selection = _selectedEntityId;
        _importingSprites = true;
        ImportLibraryButton.IsEnabled = false;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = EditorLocalization.Get(assign ? "ImportOneSprite" : "ImportLibrary"),
                AllowMultiple = !assign,
                FileTypeFilter = [new FilePickerFileType(EditorLocalization.Get("SpriteImageTypes"))
                    { Patterns = ["*.png", "*.jpg", "*.jpeg"] }]
            });
            if (files.Count == 0 || !ReferenceEquals(_currentProject, project) || _switching) return;
            if (files.Any(file => !file.Path.IsFile))
                throw new InvalidDataException(EditorLocalization.Get("SpriteImportLocalOnly"));
            var paths = files.Select(file => file.Path.LocalPath).ToArray();
            if (assign && paths.Length != 1) return;
            SetStatus(EditorLocalization.Get("SpriteImporting"));
            var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
            var results = await Task.Run(() => SpriteLibraryImporter.Import(directory, paths));
            if (!ReferenceEquals(_currentProject, project) || _switching) return;
            PresentSpriteImports(results, assign, scene, selection);
        }
        catch (Exception error)
        {
            if (ReferenceEquals(_currentProject, project))
                ReportError(EditorLocalization.Get("SpriteImportFailed"), error);
        }
        finally
        {
            _importingSprites = false;
            ImportLibraryButton.IsEnabled = _currentProject is not null;
        }
    }
    /// <summary>Refreshes imported library resources; only the explicit single-image action may edit the scene.</summary>
    private void PresentSpriteImports(SpriteImportEntry[] results, bool assign, ForgeSceneManifest scene, Guid? selection)
    {
        var successful = results.Where(item => item.AssetPath is not null).ToArray();
        foreach (var item in results)
            if (item.Error is not null) Log($"{item.SourceName}: {item.Error}");
        if (successful.Length > 0)
        {
            var path = successful[0].AssetPath!;
            // Detach controls before disposing affected bitmap resources; invalidate any older lookup scope.
            _spriteCacheRevision++;
            SceneCanvas.Children.Clear();
            foreach (var item in successful)
            {
                var asset = item.AssetPath!;
                if (_spriteBitmaps.Remove(asset, out var bitmap))
                {
                    _spriteTints.RemoveSource(bitmap);
                    bitmap.Dispose();
                }
                _invalidSpriteAssets.Remove(asset);
            }
            RenderScene();
            RefreshSpriteAssets(path);
            if (assign && ReferenceEquals(_currentScene, scene) && _selectedEntityId == selection &&
                _groupSelection.Length <= 1 && !_saving && !_confirming)
                OnAssignSpriteClick(this, new RoutedEventArgs());
            else if (assign)
                SetStatus(EditorLocalization.Get("SpriteImportedOnly"));
        }
        if (!assign || successful.Length == 0)
            SetStatus(EditorLocalization.Format("SpriteImportResult", successful.Count(item => !item.Reused),
                successful.Count(item => item.Reused), results.Length - successful.Length));
    }

}
