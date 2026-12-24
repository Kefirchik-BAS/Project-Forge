using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record SpriteAssetEntry(string AssetPath)
    {
        /// <summary>Displays the short image filename while retaining its project-relative identity.</summary>
        public override string ToString() => Path.GetFileName(AssetPath);
    }

    /// <summary>Lists only direct, supported image files within a project's real Assets/Sprites folder.</summary>
    private void RefreshSpriteAssets(string? selectedPath = null)
    {
        var entries = new List<SpriteAssetEntry>();
        if (_currentProject is { } project)
        {
            var root = Path.GetDirectoryName(project.ProjectFilePath)!;
            var folder = Path.Combine(root, "Assets", "Sprites");
            try
            {
                if (Directory.Exists(folder) && !IsAssetLink(Path.Combine(root, "Assets")) && !IsAssetLink(folder))
                {
                    foreach (var file in Directory.EnumerateFiles(folder).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                    {
                        var relative = "Assets/Sprites/" + Path.GetFileName(file);
                        if (ForgeSceneSprite2D.IsValidAssetPath(relative) && !IsAssetLink(file))
                            entries.Add(new SpriteAssetEntry(relative));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log(exception.Message);
            }
        }
        SpriteAssetsList.ItemsSource = entries;
        SpriteAssetsList.SelectedItem = entries.FirstOrDefault(entry => entry.AssetPath == selectedPath);
        AssignSpriteButton.IsEnabled = SpriteAssetsList.SelectedItem is SpriteAssetEntry;
    }

    /// <summary>Rejects junctions and symbolic links rather than exposing assets outside the project.</summary>
    private static bool IsAssetLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    /// <summary>Revalidates the direct project-relative file before assigning a sprite reference.</summary>
    private bool IsUsableSpriteAsset(string assetPath)
    {
        if (_currentProject is null || !ForgeSceneSprite2D.IsValidAssetPath(assetPath) || assetPath.Split('/').Length != 3)
            return false;
        var root = Path.GetDirectoryName(_currentProject.ProjectFilePath)!;
        var assets = Path.Combine(root, "Assets");
        var folder = Path.Combine(assets, "Sprites");
        var fullPath = Path.Combine(folder, Path.GetFileName(assetPath));
        try
        {
            return File.Exists(fullPath) && !IsAssetLink(assets) && !IsAssetLink(folder) && !IsAssetLink(fullPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Enables assignment only while a valid entry is selected.</summary>
    private void OnSpriteAssetSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        AssignSpriteButton.IsEnabled = SpriteAssetsList.SelectedItem is SpriteAssetEntry;
        UpdateAnimationButtons();
    }

    /// <summary>Refreshes imported and manually added images without changing the scene.</summary>
    private void OnRefreshSpriteAssetsClick(object? sender, RoutedEventArgs e) =>
        RefreshSpriteAssets((SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath);

    /// <summary>Assigns an existing image to the selected object, or creates one if nothing is selected.</summary>
    private void OnAssignSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry)
            return;
        var path = entry.AssetPath;
        if (!IsUsableSpriteAsset(path) || GetSpriteBitmap(path) is null)
        {
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return;
        }

        var entity = _currentScene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is not null && ForgeSceneSprite2D.ReadAssetPath(entity) == path) return;
        RememberScene();
        if (entity is null)
        {
            entity = ForgeSceneSprite2D.Write(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path);
            _currentScene = _currentScene with { Entities = _currentScene.Entities.Append(entity).ToArray() };
        }
        else
        {
            var id = entity.Id;
            _currentScene = _currentScene with
            {
                Entities = _currentScene.Entities.Select(item => item.Id == id ? ForgeSceneSprite2D.Write(item, path) : item).ToArray()
            };
        }
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get("SpriteAssigned"));
    }

    /// <summary>Removes a reference from the selected object in one undoable edit, without deleting the resource.</summary>
    private void OnRemoveSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming) return;
        var entity = _currentScene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null || ForgeSceneSprite2D.ReadAssetPath(entity) is null) return;
        RememberScene();
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities.Select(item => item.Id == entity.Id ? ForgeSceneSprite2D.Remove(item) : item).ToArray()
        };
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get("SpriteRemoved"));
    }

    /// <summary>Synchronizes the sprite component section with the current inspector selection.</summary>
    private void UpdateSpriteInspector(ForgeSceneEntity? entity)
    {
        var path = entity is null ? null : ForgeSceneSprite2D.ReadAssetPath(entity);
        SelectedSpriteAssetText.Text = path ?? EditorLocalization.Get("NoSpriteAssigned");
        RemoveSpriteButton.IsEnabled = path is not null;
    }
}
