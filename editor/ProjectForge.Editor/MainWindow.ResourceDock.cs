using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private ResourceBrowserView? _resourceDock;
    private bool _restoringResourceTab;
    private ResourceViewState? _resourceState;
    private ResourceFavorites? _resourceFavorites;
    private IPointer? _dockPointer;
    private string? _dockDragPath;

    /// <summary>Do not let the next project inherit previews, queries or bookmarks from this one.</summary>
    private void ResetResourceViews()
    {
        CloseFloatingResourceBrowser();
        ReleaseResourceDock();
        _resourceState = null;
        _resourceFavorites = null;
    }

    /// <summary>Keep only UI state when hidden. Unhook the view before any pending scan can return.</summary>
    private void ReleaseResourceDock()
    {
        if (_resourceDock is not { } view) return;
        EndResourceDrag();
        _resourceState = view.State;
        _resourceDock = null;
        view.Release();
        ResourceDockHost.Content = null;
    }

    /// <summary>Show one catalog at a time, carrying filters and the exact selected path between hosts.</summary>
    private void UpdateResourceDock(bool visible)
    {
        OutputTextBox.IsVisible = !visible;
        ConsoleTabButton.Classes.Set("primary", !visible);
        ResourceTabButton.Classes.Set("primary", visible);
        ResourceDockHost.IsVisible = LocateResourceButton.IsVisible = FloatResourceButton.IsVisible =
            HideResourceButton.IsVisible = visible;
        if (!visible || _currentProject is not { } project)
        {
            ResourceReadyLibraryButton.IsVisible = ResourceReadyLibraryButton.IsEnabled = false;
            ReleaseResourceDock();
            return;
        }
        if (_resourceDock is not null) return;
        if (_floatingResourceBrowser is { } floating)
        {
            _resourceState = floating.Browser.State;
            CloseFloatingResourceBrowser();
        }

        ResourceBrowserView? view = null;
        ForgeProjectManifest? Resolve() =>
            view is not null && ReferenceEquals(view, _resourceDock) && _currentProject is { } active &&
            active.ProjectId == project.ProjectId && active.ProjectFilePath == project.ProjectFilePath ? active : null;
        view = BuildResourceView(project, Resolve, true, false, _resourceState);
        _resourceDock = view;
        view.CategoryChanged = () => { if (ReferenceEquals(_resourceDock, view)) RefreshStudioFooterTabs(); };
        view.ActivateEntry = async entry =>
        {
            if (Resolve() is { } current && CanUseResources()) await NavigateResourceAsync(current, entry);
        };
        view.PlaceSprite = entry =>
        {
            if (Resolve() is not null && ArmResourceSprite(entry)) SceneCanvas.Focus();
        };

        view.Preview.PointerPressed += OnResourceDragStart;
        view.Preview.PointerMoved += OnResourceDragMove;
        view.Preview.PointerReleased += OnResourceDragEnd;
        view.Preview.PointerCaptureLost += (_, e) => { if (_dockPointer == e.Pointer) EndResourceDrag(); };
        ResourceDockHost.Content = view;
        if (!_restoringResourceTab) _ = view.RefreshAsync();
    }

    /// <summary>Preserve separate splitter heights and restore the previous console visibility on toggle.</summary>
    private void SetResourceTab(bool active, bool focus = false, bool showConsole = false)
    {
        if (!CanUseResources() || _isPanning || _brushStroke is not null) return;
        var current = CapturePanels();
        _layout = current with { ResourceTab = active, Output = showConsole || current.Output };
        _focusScene = false;
        _bottomPanelCollapsed = false; // explicit tab navigation reopens the bottom pane
        ArrangePanels();
        SavePanels();
        if (focus && active) _resourceDock?.FocusSearch();
        else if (!active) SceneCanvas.Focus();
    }

    /// <summary>Explicitly return to the console even if the previous layout hid it.</summary>
    private void OnConsoleTab(object? sender, RoutedEventArgs args) => SetResourceTab(false, showConsole: true);

    /// <summary>Open a real resource family directly from the Studio footer; all tabs share the same catalog.</summary>
    private void OnStudioResourceCategory(object? sender, RoutedEventArgs args)
    {
        if (!CanUseResources() || _isPanning || _brushStroke is not null ||
            sender is not Button { Tag: string key }) return;
        ProjectResourceKind? kind = key switch
        {
            "All" => null,
            "Sprite" => ProjectResourceKind.Sprite,
            "Prefab" => ProjectResourceKind.Prefab,
            "Audio" => ProjectResourceKind.Audio,
            _ => null
        };
        if (key is not ("All" or "Sprite" or "Prefab" or "Audio")) return;
        SetResourceTab(true);
        _resourceDock?.SelectCategory(kind);
        RefreshStudioFooterTabs();
    }

    /// <summary>Highlight only the currently visible dock family. The generic Resources tab also covers the other catalog families.</summary>
    private void RefreshStudioFooterTabs()
    {
        bool assets = OutputPanelBorder.IsVisible && _layout.ResourceTab && _resourceDock is not null;
        var kind = _resourceDock?.State.Kind;
        StudioAssetsTab.Classes.Set("active", assets && kind is not (ProjectResourceKind.Sprite or ProjectResourceKind.Prefab or ProjectResourceKind.Audio));
        StudioSpritesTab.Classes.Set("active", assets && kind == ProjectResourceKind.Sprite);
        StudioObjectsTab.Classes.Set("active", assets && kind == ProjectResourceKind.Prefab);
        StudioAudioTab.Classes.Set("active", assets && kind == ProjectResourceKind.Audio);
        StudioConsoleTab.Classes.Set("active", OutputPanelBorder.IsVisible && !_layout.ResourceTab);
        bool hasBuiltIns=assets&&kind is (ProjectResourceKind.Sprite or ProjectResourceKind.Audio);
        ResourceReadyLibraryButton.IsVisible=ResourceReadyLibraryButton.IsEnabled=hasBuiltIns;
        if(hasBuiltIns)
        {
            string caption=EditorLocalization.Get(kind==ProjectResourceKind.Sprite?"StudioReadySpritesHint":"StudioReadySoundsHint");
            ToolTip.SetTip(ResourceReadyLibraryButton,caption);
            Avalonia.Automation.AutomationProperties.SetName(ResourceReadyLibraryButton,caption);
        }
    }

    /// <summary>Open the appropriate built-in library directly from its resource family; do not create assets merely by browsing.</summary>
    private async void OnStudioResourceLibraryClick(object? sender,RoutedEventArgs args)
    {
        if(sender!=ResourceReadyLibraryButton||!ResourceReadyLibraryButton.IsEffectivelyVisible||
            !ResourceReadyLibraryButton.IsEnabled||!CanUseResources()||_isPanning||_brushStroke is not null||
            _eraseOperation is not null||_dockPointer is not null||_runtimeService is not null||_boundPreviewBusy||
            _bindingBusy||_currentProject is not {} project||_currentScene is not {} scene||_resourceDock is not {} dock)return;
        if(dock.State.Kind==ProjectResourceKind.Sprite)
        {
            await BrowsePrototypeSpritesAsync(project,scene,locateImported:true);
            return;
        }
        if(dock.State.Kind!=ProjectResourceKind.Audio)return;
        // The audio picker returns only an explicit confirmation; preserve the exact project, scene and catalog host.
        bool Current()=>ReferenceEquals(_currentProject,project)&&ReferenceEquals(_currentScene,scene)&&
            ReferenceEquals(_resourceDock,dock)&&dock.State.Kind==ProjectResourceKind.Audio;
        _confirming=true;
        try
        {
            var choice=await new BuiltInSoundWindow().ShowDialog<BuiltInSoundCatalog.Entry?>(this);
            if(choice is null||!Current())return;
            var asset=await Task.Run(()=>ProjectAudioAssets.ImportReadyAsync(Path.GetDirectoryName(project.ProjectFilePath)!,choice));
            if(!Current())return;
            await dock.LocateAsync(ProjectResourceKind.Audio,asset.RelativePath);
            SetStatus(EditorLocalization.Format("StudioReadySoundImported",asset.RelativePath));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("ReadySoundTitle"),error);}
        finally{_confirming=false;}
    }

    /// <summary>Open the resource tab or focus the existing query for immediate replacement.</summary>
    private void OnResourcesTab(object? sender, RoutedEventArgs args) => SetResourceTab(true, focus: true);

    /// <summary>Allow the shortcut to reopen the dock from scene focus or a hidden output panel.</summary>
    private void OnToggleResourceDock(object? sender, RoutedEventArgs args) =>
        SetResourceTab(_resourceDock is null, focus: true);

    /// <summary>Jump from the primary selection to its base sprite, or its material if it has no sprite.</summary>
    private async void OnLocateResource(object? sender, RoutedEventArgs args)
    {
        if (!CanUseResources()) return;
        var selected = _currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        if (selected is not null && ForgeSceneSprite2D.ReadAssetPath(selected) is { } path)
        {
            SetResourceTab(true);
            if (_resourceDock is { } dock) await dock.LocateAsync(ProjectResourceKind.Sprite, path);
        }
        else if (selected is not null && SceneMaterials.Read(selected) is Guid material)
        {
            SetResourceTab(true);
            if (_resourceDock is { } dock)
                await dock.LocateAsync(ProjectResourceKind.Material, ProjectResourceCatalog.MaterialKey(material));
        }
        else SetStatus(EditorLocalization.Get("DockNoSource"));
    }

    /// <summary>Select exact object users; HUD and tiles are reported but have no hierarchy entity selection.</summary>
    private void SelectResourceUsers(ProjectResourceEntry entry)
    {
        if(!CanUseResources()||_currentScene is not {} scene||_isPanning||_brushStroke is not null||
            _eraseOperation is not null||_dockPointer is not null||_hierarchyDrag is not null||_runtimeService is not null)return;
        try
        {
            var ids=SceneResourceUsageIndex.ObjectUsers(scene,entry);
            var use=SceneResourceUsageIndex.For(scene).GetValueOrDefault(entry.RelativePath);
            if(ids.Length>0)
            {
                CancelSpritePlacement();
                RefreshHierarchy(selectionIds:ids);
                SceneCanvas.Focus();
            }
            SetStatus(entry.Kind==ProjectResourceKind.Sprite?
                SceneResourceUsageIndex.Describe(entry.Kind,use)+" · "+EditorLocalization.Get("DockUseObjectOnly"):
                EditorLocalization.Format("DockUseCount",ids.Length));
        }
        catch(InvalidDataException){SetStatus(EditorLocalization.Get("DockUsageUnavailable"),warning:true);}
    }

    /// <summary>Stage a whole sprite using the regular placement tool. A prior atlas selection must not leak in.</summary>
    private bool ArmResourceSprite(ProjectResourceEntry entry)
    {
        if (!CanUseResources() || _isPanning || _brushStroke is not null || _currentScene is null ||
            entry.Kind != ProjectResourceKind.Sprite || _currentProject is not { } project) return false;
        // The catalog already has the selected preview. Do not enumerate, refilter or change the sprite library.
        if (_resourceDock is { } view && view.Selected == entry && view.Preview.Source is not null &&
            ProjectResourceCatalog.IsAvailable(Path.GetDirectoryName(project.ProjectFilePath)!, entry) &&
            IsUsableSpriteAsset(entry.RelativePath))
        {
            CancelSpritePlacement();
            ArmSpritePlacement(entry.RelativePath, null);
            return true;
        }
        SetStatus(EditorLocalization.Get("ResourceUnavailable"));
        return false;
    }

    /// <summary>Capture the preview image, never a path from another application or an arbitrary drag payload.</summary>
    private void OnResourceDragStart(object? sender, PointerPressedEventArgs e)
    {
        if (_dockPointer is not null || _resourceDock is not { Selected: { Kind: ProjectResourceKind.Sprite } sprite } view ||
            sender != view.Preview || !e.GetCurrentPoint(view.Preview).Properties.IsLeftButtonPressed ||
            !BeginResourceDrag(sprite)) return;
        _dockPointer = e.Pointer;
        e.Pointer.Capture(view.Preview);
        e.Handled = true;
    }

    /// <summary>Remember the exact sprite selected at press time independently of subsequent filters.</summary>
    private bool BeginResourceDrag(ProjectResourceEntry sprite)
    {
        if (!ArmResourceSprite(sprite)) return false;
        _dockDragPath = sprite.RelativePath;
        return true;
    }

    /// <summary>Reject releases outside the viewport or following a selection, project or tool change.</summary>
    private bool ValidResourceDrop(Point location) =>
        _dockDragPath is { } path && path == _placementAsset && _resourceDock?.Selected?.RelativePath == path &&
        !_brushMode && !_stampMode && CanUseResources() && !_isPanning && SceneCanvas.IsEffectivelyVisible &&
        location.X >= 0 && location.Y >= 0 && location.X < SceneCanvas.Bounds.Width && location.Y < SceneCanvas.Bounds.Height;

    /// <summary>Reuse the scene's placement ghost and world-space grid while crossing the panel boundary.</summary>
    private void OnResourceDragMove(object? sender, PointerEventArgs e)
    {
        if (_dockPointer != e.Pointer) return;
        var point = e.GetPosition(SceneCanvas);
        if (!e.GetCurrentPoint(SceneCanvas).Properties.IsLeftButtonPressed) EndResourceDrag();
        else if (ValidResourceDrop(point)) UpdatePlacementGhost(point, _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        else HidePlacementGhost();
        e.Handled = true;
    }

    /// <summary>Commit exactly once using the same snapping and undo path as a canvas click.</summary>
    private void OnResourceDragEnd(object? sender, PointerReleasedEventArgs e)
    {
        if (_dockPointer != e.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        var point = e.GetPosition(SceneCanvas);
        FinishResourceDrop(point, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        e.Handled = true;
    }

    /// <summary>Complete or cancel a preview drag, always releasing the captured pointer.</summary>
    private void FinishResourceDrop(Point point, bool shift)
    {
        try
        {
            if (!ValidResourceDrop(point)) return;
            TryPlaceSprite(point, _snapAlways || shift);
            SceneCanvas.Focus();
        }
        finally { EndResourceDrag(); }
    }

    /// <summary>Disarm on Escape, capture loss or host disposal without disturbing a different active tool.</summary>
    private void EndResourceDrag()
    {
        var pointer = _dockPointer;
        if (_dockDragPath is null) return;
        _dockPointer = null;
        if (_placementAsset == _dockDragPath && !_brushMode && !_stampMode) CancelSpritePlacement();
        _dockDragPath = null;
        if (pointer is not null && pointer.Captured == _resourceDock?.Preview) pointer.Capture(null);
    }
}
