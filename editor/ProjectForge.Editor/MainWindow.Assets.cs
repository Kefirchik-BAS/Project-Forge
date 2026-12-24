using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record SpriteAssetEntry(string AssetPath)
    {
        /// <summary>Displays the short image filename while retaining its project-relative identity.</summary>
        public override string ToString() => Path.GetFileName(AssetPath);
    }

    private SpriteAssetEntry[] _allSpriteAssets = [];
    private Bitmap? _assetPreviewBitmap;
    private string? _placementAsset;
    private bool _refreshingAssets;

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
        _allSpriteAssets = entries.ToArray();
        // Imports may select a new file that the old filter would hide.
        if (selectedPath is not null && !MatchesSpriteSearch(selectedPath))
        {
            _refreshingAssets = true;
            SpriteAssetSearch.Text = "";
            _refreshingAssets = false;
        }
        ApplySpriteFilter(selectedPath);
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

    /// <summary>Matches filename only, without modifying selection or scene data.</summary>
    private bool MatchesSpriteSearch(string path) => Path.GetFileName(path).Contains(
        SpriteAssetSearch.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);

    /// <summary>Updates the filtered list without re-enumerating the project on each keystroke.</summary>
    private void ApplySpriteFilter(string? selectedPath)
    {
        CancelSpritePlacement();
        _refreshingAssets = true;
        try
        {
            var visible = _allSpriteAssets.Where(entry => MatchesSpriteSearch(entry.AssetPath)).ToArray();
            SpriteAssetsList.ItemsSource = visible;
            SpriteAssetsList.SelectedItem = visible.FirstOrDefault(entry => entry.AssetPath == selectedPath);
            SpriteAssetCount.Text = EditorLocalization.Format("FilteredObjectCount", visible.Length, _allSpriteAssets.Length);
            if (string.IsNullOrWhiteSpace(SpriteAssetSearch.Text))
                SpriteAssetCount.Text = EditorLocalization.Format("SpriteAssetCount", visible.Length);
        }
        finally { _refreshingAssets = false; }
        UpdateSpriteAssetPreview();
    }

    /// <summary>Filters the resource list as the user types, retaining only a visible selection.</summary>
    private void OnSpriteAssetSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_refreshingAssets)
            ApplySpriteFilter((SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath);
    }

    /// <summary>Clears the sprite filename filter.</summary>
    private void OnClearSpriteSearchClick(object? sender, RoutedEventArgs e)
    {
        SpriteAssetSearch.Text = "";
        SpriteAssetSearch.Focus();
    }

    /// <summary>Releases only the selected-asset preview; scene bitmaps have their own lifetime.</summary>
    private void ClearSpriteAssetPreview()
    {
        SpriteAssetPreview.Source = null;
        _assetPreviewBitmap?.Dispose();
        _assetPreviewBitmap = null;
        SpriteAssetPreviewPanel.IsVisible = false;
    }

    /// <summary>Decodes only the selected resource and shows its original dimensions, or a load error.</summary>
    private void UpdateSpriteAssetPreview()
    {
        ClearSpriteAssetPreview();
        var entry = SpriteAssetsList.SelectedItem as SpriteAssetEntry;
        if (entry is not null && IsUsableSpriteAsset(entry.AssetPath))
        {
            try { _assetPreviewBitmap = LoadSpriteBitmap(entry.AssetPath); }
            catch (Exception error) { Log(error.Message); }
        }
        SpriteAssetPreview.Source = _assetPreviewBitmap;
        SpriteAssetPreviewPanel.IsVisible = entry is not null;
        SpriteAssetDetails.Text = _assetPreviewBitmap is { } bitmap
            ? EditorLocalization.Format("SpriteAssetDimensions", bitmap.PixelSize.Width, bitmap.PixelSize.Height)
            : EditorLocalization.Get("SpriteUnavailable");
        AssignSpriteButton.IsEnabled = _assetPreviewBitmap is not null;
        PlaceSpriteButton.IsEnabled = _assetPreviewBitmap is not null && _currentScene is not null;
        UpdateAnimationButtons();
    }

    /// <summary>Changes selected resource, cancelling any pending placement.</summary>
    private void OnSpriteAssetSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingAssets) return;
        CancelSpritePlacement();
        UpdateSpriteAssetPreview();
    }

    /// <summary>Refreshes imported and manually changed images without modifying scene history.</summary>
    private void OnRefreshSpriteAssetsClick(object? sender, RoutedEventArgs e)
    {
        SceneCanvas.Children.Clear();
        ClearSpriteCache();
        RefreshSpriteAssets((SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath);
        RenderScene();
    }

    /// <summary>Arms one new object placement using the currently selected asset, or cancels it.</summary>
    private void OnPlaceSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (_placementAsset is not null)
        {
            CancelSpritePlacement();
            SetStatus(EditorLocalization.Get("SpritePlacementCancelled"));
            return;
        }
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _assetPreviewBitmap is null || !IsUsableSpriteAsset(entry.AssetPath)) return;
        _placementAsset = entry.AssetPath;
        SpritePlacementHint.IsVisible = true;
        PlaceSpriteButton.Content = EditorLocalization.Get("CancelSpritePlacement");
        SetStatus(EditorLocalization.Get("SpritePlacementHint"));
    }

    /// <summary>Disarms placement without modifying the scene.</summary>
    private void CancelSpritePlacement()
    {
        _placementAsset = null;
        SpritePlacementHint.IsVisible = false;
        PlaceSpriteButton.Content = EditorLocalization.Get("PlaceSprite");
    }

    /// <summary>Creates a separate top-layer object at the camera-correct click; optional Shift snaps in world space.</summary>
    private bool TryPlaceSprite(Point point, bool snap)
    {
        if (_placementAsset is not string path || _currentScene is null) return false;
        if (_switching || _confirming || _saving || _dragEntityId.HasValue) return true;
        CancelSpritePlacement();
        if (!IsUsableSpriteAsset(path) || GetSpriteBitmap(path) is null)
        {
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return true;
        }
        var x = (point.X - SceneCanvas.Bounds.Width / 2 - _cameraOffset.X) / _cameraZoom;
        var y = (point.Y - SceneCanvas.Bounds.Height / 2 - _cameraOffset.Y) / _cameraZoom;
        if (!double.IsFinite(x) || !double.IsFinite(y)) return true;
        x = Math.Clamp(snap ? Math.Round(x / 16) * 16 : x, -10000, 10000);
        y = Math.Clamp(snap ? Math.Round(y / 16) * 16 : y, -10000, 10000);
        var entity = ForgeSceneSprite2D.Write(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path);
        entity = ForgeSceneTransform2D.Write(entity, new ForgeTransform2D(x, y, 0, 1, 1));
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Append(entity).ToArray() };
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get("SpritePlacementDone"));
        return true;
    }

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
