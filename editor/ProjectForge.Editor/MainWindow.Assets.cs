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
    private (ForgeProjectManifest Project, string Path, byte[] Digest)? _assetPreviewRevision;
    private string? _placementAsset;
    private TileSourceRect? _assetRegion, _placementRegion;
    private bool _refreshingAssets;

    /// <summary>Lists only direct, supported image files within a project's real Assets/Sprites folder.</summary>
    private void RefreshSpriteAssets(string? selectedPath = null, bool revealSelection = true)
    {
        // A shape already placed on the scene can select its new reusable resource without scrolling
        // the entire nested rail away from the hierarchy. Normal explicit library operations restore
        // ordinary automatic reveal; keep the policy through delayed filename-filter refreshes.
        SpriteAssetsList.AutoScrollToSelectedItem = revealSelection;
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
    private void ApplySpriteFilter(string? selectedPath, bool searchOnly = false)
    {
        var retainedRegion = (SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath == selectedPath ? _assetRegion : null;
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
        UpdateSpriteAssetPreview(retainedRegion, searchOnly);
    }

    /// <summary>Filters the resource list as the user types, retaining only a visible selection.</summary>
    private void OnSpriteAssetSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_refreshingAssets)
            ApplySpriteFilter((SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath, searchOnly: true);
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
        _assetRegion = null;
        SelectLibraryRegionButton.IsEnabled = ClearLibraryRegionButton.IsEnabled = false;
        PreviousLibraryRegionButton.IsEnabled = NextLibraryRegionButton.IsEnabled = false;
        _assetPreviewBitmap?.Dispose();
        _assetPreviewBitmap = null;
        _assetPreviewRevision = null;
        SpriteAssetPreviewPanel.IsVisible = false;
    }

    /// <summary>Decodes only the selected resource and shows its original dimensions, or a load error.</summary>
    private void UpdateSpriteAssetPreview(TileSourceRect? retainedRegion = null, bool searchOnly = false)
    {
        var entry = SpriteAssetsList.SelectedItem as SpriteAssetEntry;
        bool reuse = searchOnly && _assetPreviewBitmap is not null &&
            _assetPreviewRevision is { } reviewed && ReferenceEquals(reviewed.Project, _currentProject) &&
            reviewed.Path == entry?.AssetPath && !_saving && !_switching && !_confirming &&
            !OwnedWindows.Any(window => window.IsVisible && window.IsDialog);
#if FORGE_EDITOR_TEST
        bool previous = Environment.GetEnvironmentVariable("FORGE_DISABLE_SPRITE_SEARCH_PREVIEW_REUSE") == "1";
        reuse &= !previous;
#endif
        if (!reuse) ClearSpriteAssetPreview();
        try
        {
            if (entry is not null && _currentProject is { } project && IsUsableSpriteAsset(entry.AssetPath))
            {
                var encoded = ReadSpriteEncoded(entry.AssetPath);
                if (encoded is null) { if (reuse) ClearSpriteAssetPreview(); }
                else
                {
#if FORGE_EDITOR_TEST
                    byte[]? digest = previous ? null : System.Security.Cryptography.SHA256.HashData(encoded);
#else
                    byte[]? digest = System.Security.Cryptography.SHA256.HashData(encoded);
#endif
                    if (!reuse || digest is null || _assetPreviewRevision is not { } revision ||
                        !digest.AsSpan().SequenceEqual(revision.Digest))
                    {
                        if (reuse) ClearSpriteAssetPreview();
                        _assetPreviewBitmap = SpriteImageValidation.DecodeBoundedBitmap(encoded);
                        if (digest is not null) _assetPreviewRevision = (project, entry.AssetPath, digest);
                    }
                }
            }
            else if (reuse) ClearSpriteAssetPreview();
        }
        catch (Exception error) { if (reuse || _assetPreviewBitmap is not null) ClearSpriteAssetPreview(); Log(error.Message); }
        SpriteAssetPreviewPanel.IsVisible = entry is not null;
        SetLibraryRegion(entry is null ? null : retainedRegion);
        if (entry is not null && retainedRegion.HasValue && !_assetRegion.HasValue)
            SetStatus(EditorLocalization.Get("SpriteRegionInvalid"));
        UpdateSpriteAssignButton();
        PickSpriteButton.IsEnabled = _currentProject is not null && _currentScene is not null;
        ImportLibraryButton.IsEnabled = _currentProject is not null && !_importingSprites;
        PlaceSpriteButton.IsEnabled = _assetPreviewBitmap is not null && _currentScene is not null;
        StampSpriteButton.IsEnabled = PlaceSpriteButton.IsEnabled;
        PaintSpriteButton.IsEnabled = EraseSpriteButton.IsEnabled = PlaceSpriteButton.IsEnabled;
        StampShapeInput.IsEnabled = StampColliderInput.IsEnabled = StampSpriteButton.IsEnabled && !_stampMode && !_brushMode;
        UpdateAnimationButtons();
    }

    /// <summary>Display an exact source cell without disposing the original decoded library bitmap.</summary>
    private void SetLibraryRegion(TileSourceRect? region)
    {
        var bitmap = _assetPreviewBitmap;
        _assetRegion = bitmap is not null && region is { } crop && crop.Fits(bitmap.PixelSize) ? crop : null;
        SpriteAssetPreview.Source = bitmap is null ? null : SceneSpriteRegion.Image(bitmap, _assetRegion);
        SpriteAssetDetails.Text = bitmap is null ? EditorLocalization.Get("SpriteUnavailable") :
            EditorLocalization.Format("SpriteAssetDimensions", bitmap.PixelSize.Width, bitmap.PixelSize.Height) +
            (_assetRegion is { } r ? " · " + EditorLocalization.Format("TileRegionInfo", r.X, r.Y, r.Width, r.Height) : "");
        SelectLibraryRegionButton.IsEnabled = bitmap is not null;
        ClearLibraryRegionButton.IsEnabled = _assetRegion.HasValue;
        PreviousLibraryRegionButton.IsEnabled = NextLibraryRegionButton.IsEnabled =
            bitmap is not null && _assetRegion is { } selected && selected.TryGetGrid(bitmap.PixelSize, out _);
    }

    /// <summary>Library crop is a transient authoring selection; no scene or asset files are modified.</summary>
    private async void OnLibraryRegionClick(object? sender, RoutedEventArgs e)
    {
        if (_currentProject is not { } project || _assetPreviewBitmap is not { } bitmap ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _switching || _saving || _confirming || _dragEntityId.HasValue) return;
        var keepBrush = _brushMode && _brushStroke is null && _eraseOperation is null;
        var erase = _eraseMode;
        var collider = _stampCollider;
        CancelSpritePlacement();
        if (sender == ClearLibraryRegionButton) { SetLibraryRegion(null); return; }
        if (sender == PreviousLibraryRegionButton || sender == NextLibraryRegionButton)
        {
            if (_assetRegion is not { } selected || !selected.TryGetGrid(bitmap.PixelSize, out _)) return;
            SetLibraryRegion(selected.Step(bitmap.PixelSize, sender == PreviousLibraryRegionButton ? -1 : 1));
            if (keepBrush) ArmBrush(entry.AssetPath, collider, erase, _assetRegion);
            return;
        }
        var dialog = new TileAtlasWindow(Path.GetDirectoryName(project.ProjectFilePath)!, entry.AssetPath, bitmap,
            _assetRegion, selectionOnly: true);
        var result = await dialog.ShowDialog<TileAtlasResult?>(this);
        if (result?.Region is { } region && ReferenceEquals(project, _currentProject) &&
            ReferenceEquals(bitmap, _assetPreviewBitmap) &&
            (SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath == entry.AssetPath)
            SetLibraryRegion(region);
    }

    /// <summary>Apply a whole-image or cropped sprite reference in the same authored transaction.</summary>
    private static ForgeSceneEntity WithLibrarySprite(ForgeSceneEntity entity, string path, TileSourceRect? region) =>
        SceneSpriteRegion.Write(ForgeSceneSprite2D.Write(entity, path), region);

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
        if (_spritePickerMode) CancelSpritePlacement();
        if (_placementAsset is not null)
        {
            var wasStamp = _stampMode || _brushMode;
            CancelSpritePlacement();
            if (!wasStamp)
            {
                SetStatus(EditorLocalization.Get("SpritePlacementCancelled"));
                return;
            }
        }
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
            _assetPreviewBitmap is null || !IsUsableSpriteAsset(entry.AssetPath)) return;
        ArmSpritePlacement(entry.AssetPath, _assetRegion);
    }

    /// <summary>Arm the same canvas tool from either the sprite library or the project browser.</summary>
    private void ArmSpritePlacement(string path, TileSourceRect? region)
    {
        CancelPrefabPlacement();
        _placementAsset = path;
        _placementRegion = region;
        SpritePlacementHint.IsVisible = true;
        SpritePlacementMessage.Text = EditorLocalization.Get("SpritePlacementHint");
        PlaceSpriteButton.Content = EditorLocalization.Get("CancelSpritePlacement");
        SetStatus(EditorLocalization.Get("SpritePlacementHint"));
    }

    private ForgeSceneEntity? _ghostEntity;
    private Border? _ghost;

    /// <summary>Uses the same camera and grid conversion for the preview and final object.</summary>
    private ForgeTransform2D? PlacementTransform(Point point, bool snap)
    {
        var x = (point.X - SceneCanvas.Bounds.Width / 2 - _cameraOffset.X) / _cameraZoom;
        var y = (point.Y - SceneCanvas.Bounds.Height / 2 - _cameraOffset.Y) / _cameraZoom;
        if (!double.IsFinite(x) || !double.IsFinite(y)) return null;
        x = Math.Clamp(snap ? SnapWorld(x) : x, -10000, 10000);
        y = Math.Clamp(snap ? SnapWorld(y) : y, -10000, 10000);
        return new ForgeTransform2D(x, y, 0, 1, 1);
    }

    /// <summary>Detaches the temporary marker without touching scene history.</summary>
    private void HidePlacementGhost()
    {
        if (_ghost is null) return;
        SceneCanvas.Children.Remove(_ghost);
        _ghost = null;
    }

    /// <summary>Leaving the viewport hides the marker but keeps the selected tool active.</summary>
    private void OnPlacementExited(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        HidePlacementGhost();
        PrefabPlacementCanvas.Children.Clear();
        if (_brushStroke is null) HideBrushGhost();
    }

    /// <summary>Reuses one noninteractive marker while the pointer moves.</summary>
    private void UpdatePlacementGhost(Point point, bool snap)
    {
        if (_brushMode) { UpdateBrushGhost(point); return; }
        if (_stampMode) { UpdateStampGhost(point); return; }
        if (_placementAsset is not string path || PlacementTransform(point, snap) is not { } transform) return;
        _ghostEntity ??= WithLibrarySprite(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path, _placementRegion);
        var size = MarkerSize(_ghostEntity, transform);
        var center = ScreenCenter(transform);
        _ghost ??= new Border
        {
            IsHitTestVisible = false, Opacity = 0.6, BorderThickness = new Thickness(2),
            BorderBrush = Avalonia.Media.Brushes.Orange, Child = CreateSceneMarkerContent(_ghostEntity)
        };
        _ghost.Width = size.Width;
        _ghost.Height = size.Height;
        Canvas.SetLeft(_ghost, center.X - size.Width / 2);
        Canvas.SetTop(_ghost, center.Y - size.Height / 2);
        if (_ghost.Parent is null) SceneCanvas.Children.Add(_ghost);
    }

    /// <summary>Disarms placement without modifying the scene.</summary>
    private void CancelSpritePlacement()
    {
        CancelPrefabPlacement();
        HidePlacementGhost();
        CancelBrushStroke();
        _brushMode = _eraseMode = _spritePickerMode = false;
        PickSpriteButton.Content = EditorLocalization.Get("PickSprite");
        _eraseOperation = null;
        EraseSpriteButton.Content = EditorLocalization.Get("EraseSprite");
        PaintSpriteButton.Content = EditorLocalization.Get("PaintSprite");
        _ghostEntity = null;
        _placementAsset = null;
        _placementRegion = null;
        _stampMode = false;
        _stampCollider = false;
        _stampStart = null;
        StampShapeInput.IsEnabled = StampColliderInput.IsEnabled = StampSpriteButton.IsEnabled;
        StampSpriteButton.Content = EditorLocalization.Get("StampSprite");
        SpritePlacementHint.IsVisible = false;
        PlaceSpriteButton.Content = EditorLocalization.Get("PlaceSprite");
    }

    /// <summary>Creates a separate top-layer object at the camera-correct click; optional Shift snaps in world space.</summary>
    private bool TryPlaceSprite(Point point, bool snap, bool repeat = false)
    {
        if (_placementAsset is not string path || _currentScene is null) return false;
        if (_switching || _confirming || _saving || _dragEntityId.HasValue) return true;
        if (_brushMode) return true; // Brush commits only on pointer release.
        if (_stampMode) return TryStampSprite(point, path);
        var region = _placementRegion;
        CancelSpritePlacement();
        if (!IsUsableSpriteAsset(path) || !SceneSpriteRegion.Pixels(GetSpriteBitmap(path), region).HasValue)
        {
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return true;
        }
        if (PlacementTransform(point, snap) is not { } transform) return true;
        var entity = WithLibrarySprite(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path, region);
        entity = ForgeSceneTransform2D.Write(entity, transform);
        RememberScene();
        _currentScene = _currentScene with { Entities = _currentScene.Entities.Append(entity).ToArray() };
        RefreshHierarchy(entity.Id);
        if (repeat)
        {
            ArmSpritePlacement(path, region);
            UpdatePlacementGhost(point, snap);
        }
        else SetStatus(EditorLocalization.Get("SpritePlacementDone"));
        return true;
    }

    /// <summary>Reflects explicit group assignment without altering the selected resource.</summary>
    private void UpdateSpriteAssignButton()
    {
        AssignSpriteButton.IsEnabled = _assetPreviewBitmap is not null && _currentScene is not null;
        AssignSpriteButton.Content = _groupSelection.Length > 1
            ? EditorLocalization.Format("AssignSpriteGroup", _groupSelection.Length)
            : EditorLocalization.Get("AssignSprite");
    }

    /// <summary>Assigns a base image to every selected object in one edit, or creates one with no selection.</summary>
    private void OnAssignSpriteClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry || ProtectedSelection())
            return;
        var path = entry.AssetPath;
        var region = _assetRegion;
        if (!IsUsableSpriteAsset(path) || !SceneSpriteRegion.Pixels(GetSpriteBitmap(path), region).HasValue)
        {
            SetStatus(EditorLocalization.Get("SpriteUnavailable"));
            return;
        }
        var selection = SelectedIds();
        var ids = selection.ToHashSet();
        if (ids.Count == 0)
        {
            var entity = WithLibrarySprite(CreateSceneEntity(Path.GetFileNameWithoutExtension(path)), path, region);
            RememberScene();
            _currentScene = _currentScene with { Entities = _currentScene.Entities.Append(entity).ToArray() };
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("SpriteAssigned"));
            return;
        }
        var changed = _currentScene.Entities.Count(entity => ids.Contains(entity.Id) &&
            (ForgeSceneSprite2D.ReadAssetPath(entity) != path || SceneSpriteRegion.Read(entity) != region));
        if (changed == 0) return;
        RememberScene();
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities.Select(item => ids.Contains(item.Id) &&
                (ForgeSceneSprite2D.ReadAssetPath(item) != path || SceneSpriteRegion.Read(item) != region) ? WithLibrarySprite(item, path, region) : item).ToArray()
        };
        RefreshHierarchy(selectionIds: selection);
        SetStatus(selection.Length == 1 ? EditorLocalization.Get("SpriteAssigned") :
            EditorLocalization.Format("SpriteGroupAssigned", changed));
    }

    /// <summary>Assign one original gallery image directly to the exact selected static 2D object.</summary>
    private async void OnReadySpriteClick(object? sender,RoutedEventArgs e)
    {
        if(_currentScene is not {} scene||_currentProject is not {} project||_selectedEntityId is not Guid id||
            _switching||_saving||_confirming||_dragEntityId.HasValue||ProtectedSelection()||SelectedIds().Length!=1||
            ScenePrimitives3D.Read(scene).Length!=0)return;
        var entity=scene.Entities.SingleOrDefault(item=>item.Id==id);
        if(entity is null||SceneSpriteAnimation.Read(entity) is not null)return;
        bool Current()=>ReferenceEquals(scene,_currentScene)&&ReferenceEquals(project,_currentProject)&&
            _selectedEntityId==id&&SelectedIds().SequenceEqual(new[]{id})&&!ProtectedSelection()&&
            !_switching&&!_saving&&!_confirming&&!_dragEntityId.HasValue;
        var presentation=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
        try
        {
            var choice=await new PrototypeSpriteGalleryWindow(assignmentOnly:true,initialTint:presentation.TintRgb)
                .ShowDialog<PrototypeSpriteGalleryWindow.Result?>(this);
            if(choice is null||choice.Place||choice.Batch is not null||choice.TerrainAtlas||!Current())return;
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using var png=PrototypeShapeAsset.Encode(choice.Shape);
            string path=GeneratedSpriteFile.FindOrCreate(directory,_allSpriteAssets.Select(asset=>asset.AssetPath),"Prototype-"+choice.Shape,png);
            if(!Current()||!IsUsableSpriteAsset(path)||GetSpriteBitmap(path) is null)return;
            if(ForgeSceneSprite2D.ReadAssetPath(entity)==path&&SceneSpriteRegion.Read(entity) is null&&presentation.TintRgb==choice.TintRgb)
            {SetStatus(EditorLocalization.Get("ReadySpriteUnchanged"));return;}
            var updated=WithLibrarySprite(entity,path,null);
            updated=(presentation with{TintRgb=choice.TintRgb}).Write(updated);
            RememberScene();_currentScene=scene with{Entities=scene.Entities.Select(item=>item.Id==id?updated:item).ToArray()};
            RefreshSpriteAssets(path,revealSelection:false);RefreshHierarchy(id);
            if(_resourceDock is {} dock)_=dock.RefreshAsync();
            if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            SetStatus(EditorLocalization.Format("ReadySpriteAssigned",path));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("ReadySpriteTitle"),error);}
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
        var region=entity is null?null:SceneSpriteRegion.Read(entity);
        bool animated=entity is not null&&SceneSpriteAnimation.Read(entity) is not null;
        SelectedSpriteAssetText.Text=(path??EditorLocalization.Get("NoSpriteAssigned"))+
            (region is {} r?" · "+EditorLocalization.Format("TileRegionInfo",r.X,r.Y,r.Width,r.Height):"")+
            (animated&&region.HasValue?" · "+EditorLocalization.Get("SpriteRegionAnimation"):"");
        ReadySpriteButton.IsEnabled=entity is not null&&!animated&&_currentProject is not null&&SelectedIds().Length==1&&
            !ProtectedSelection()&&_currentScene is {} scene&&ScenePrimitives3D.Read(scene).Length==0;
        RemoveSpriteButton.IsEnabled = path is not null;
        SelectSpriteRegionButton.IsEnabled=path is not null&&!animated;
        ClearSpriteRegionButton.IsEnabled=region.HasValue;
    }

    /// <summary>Choose a static source cell using the existing atlas preview, with no file creation.</summary>
    private async void OnSpriteRegionClick(object? sender,RoutedEventArgs e)
    {
        if(_currentScene is not {} scene||_currentProject is not {} project||_switching||_saving||_confirming||_dragEntityId.HasValue||ProtectedSelection()) return;
        var entity=scene.Entities.FirstOrDefault(item=>item.Id==_selectedEntityId);
        if(entity is null||ForgeSceneSprite2D.ReadAssetPath(entity) is not {} path) return;
        var before=SceneSpriteRegion.Read(entity);
        TileSourceRect? next=null;
        if(sender!=ClearSpriteRegionButton)
        {
            if(SceneSpriteAnimation.Read(entity) is not null) return;
            if(GetSpriteBitmap(path) is not {} bitmap){SetStatus(EditorLocalization.Get("SpriteUnavailable"));return;}
            var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            var dialog=new TileAtlasWindow(directory,path,bitmap,before,selectionOnly:true);
            var result=await dialog.ShowDialog<TileAtlasResult?>(this);
            if(result?.Region is not {} crop||!ReferenceEquals(scene,_currentScene)||entity.Id!=_selectedEntityId) return;
            if(!crop.Fits(bitmap.PixelSize)){SetStatus(EditorLocalization.Get("SpriteRegionInvalid"));return;}
            next=crop;
        }
        if(before==next) return;
        RememberScene();
        _currentScene=scene with{Entities=scene.Entities.Select(item=>item.Id==entity.Id?SceneSpriteRegion.Write(item,next):item).ToArray()};
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get(next.HasValue?"SpriteRegionSelected":"SpriteRegionCleared"));
    }

}
