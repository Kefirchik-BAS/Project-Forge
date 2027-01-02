using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Platform;
using Avalonia.Threading;

namespace ProjectForge.Editor;

/// <summary>
/// Coordinates the editor shell, editable scene hierarchy and basic 2D scene presentation.
/// </summary>
public partial class MainWindow : Window
{
    private readonly ProjectService _projectService = new();
    private ForgeProjectManifest? _currentProject;

    private Guid? _selectedEntityId;
    private Guid? _dragEntityId;
    private Point _dragStartPointer;
    private ForgeTransform2D _dragStartTransform = ForgeTransform2D.Default;
    private readonly SpriteTintCache _spriteTints = new();
    private readonly Dictionary<string, Bitmap> _spriteBitmaps = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _invalidSpriteAssets = new(StringComparer.OrdinalIgnoreCase);
    private ForgeSceneManifest[]? _runtimeCatalog;
    private Dictionary<Guid, SceneGraphAsset>? _runtimeGraphs;
    private ForgeSceneManifest? _runtimeScene;
    private ForgeSceneManifest? _runtimeLaunchScene;

    /// <summary>Start a new run at the launch scene after victory; retry the current level after defeat.</summary>
    private void RestartGame(object? sender, RoutedEventArgs args)
    {
        if (_runtimeService?.GameEnded != true || _runtimeScene is not { } level || _runtimeCatalog is not { } catalog) return;
        var launchScene = _runtimeLaunchScene ?? level;
        bool newRun = _runtimeService.GameWon;
        var target = newRun ? launchScene : level;
        var checkpoint = _runtimeService.RetryCheckpoint;
        var entrySession = _runtimeService.RetryEntrySession();
        var entryObjects=newRun?null:_runtimeService.RetryEntryWorldObjects();
        var graphs = _runtimeGraphs;
        var placement = CaptureRuntimePreviewPlacement();
        StopRuntime();
        try { StartRuntimeLevel(target, catalog, checkpoint, graphs,
            newRun ? ForgeSessionDefaults.CreateSession(_currentProject!) : entrySession, placement, launchScene,entryObjects); }
        catch (Exception error) { StopRuntime(); ReportError("Could not restart runtime preview", error); }
    }

    /// <summary>Transient preview-only geometry retained when the native world must be recreated.</summary>
    private readonly record struct RuntimePreviewPlacement(double Width, double Height, PixelPoint Position, WindowState State);

    /// <summary>Preserve the actual user-resized client bounds and window placement, not scene/camera settings.</summary>
    private RuntimePreviewPlacement? CaptureRuntimePreviewPlacement()
    {
        if (_runtimePreview is not { IsVisible: true } view) return null;
        // A maximized window's Bounds are monitor-sized; retain its normal requested dimensions instead.
        double width = view.WindowState == WindowState.Normal ? view.Bounds.Width : view.Width;
        double height = view.WindowState == WindowState.Normal ? view.Bounds.Height : view.Height;
        if (!double.IsFinite(width) || width <= 0) width = view.Width;
        if (!double.IsFinite(height) || height <= 0) height = view.Height;
        if (!double.IsFinite(width) || width <= 0 || !double.IsFinite(height) || height <= 0) return null;
        var state = view.WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        return new RuntimePreviewPlacement(width, height, view.Position, state);
    }

    private EngineRuntimeService? _runtimeService;
    private RuntimePreviewWindow? _runtimePreview;
    private PreviewFrameClock? _runtimeTimer;
    private readonly Stopwatch _runtimeClock = new();
    private double _lastRuntimeTimestamp;
    private double _lastRuntimeStatusTimestamp;
    private long _runtimeFrameCount;
    private long _runtimeFixedStepCount;
    private bool _runtimePaused;
    private bool _refreshingHierarchy;
    private bool _changingLanguage;
    private readonly RecentProjectsService _recentProjects = new();
    private readonly ObservableCollection<RecentProjectEntry> _recentProjectItems = new();
    private double _cameraZoom = 1.0;
    private Point _cameraOffset = new(0, 0);
    private bool _isPanning;
    private Point _panStartPointer;
    private Point _panStartOffset;

    /// <summary>
    /// Initializes the editor window and its initial project-less state.
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
        RestoreEditorScheme();
        InitializeLeftRail();
        InstallTransformEditing();
        SpriteTintInputChip.Content = ForgeColorPicker.Swatch(this, SpriteTintInput);
        LightColorInputChip.Content = ForgeColorPicker.Swatch(this, LightColorInput);
        AddHandler(KeyDownEvent, OnSelectionNavigationKeyDown, RoutingStrategies.Tunnel);
        RefreshWorkspaceShortcutLabels();
        Opened += (_, _) => { RefreshInspectorHints(); RefreshEditorHints(); };
        // Keep the composition overlay independent from scene input and history.
        CamAspect.SelectionChanged += (_, _) => DrawCameraGuide();
        foreach (var field in new[] { CameraZoomInput, CamX, CamY, CamWidth, CamHeight, CamHalfLife,
            CamLeft, CamTop, CamRight, CamBottom })
            field.TextChanged += (_, _) => { if (CamGuide.IsChecked == true) DrawCameraGuide(); };
        UpdateForge.IsVisible = ForgeUpdater.Available;
        UpdateWindowTitle();
        RefreshBuildBadge();
        if (ForgeUpdater.Available) Opened += async (_, _) => await CheckVersionAsync();
        Closing += OnEditorClosing;
        Closed += (_, _) => SavePanels();
#if FORGE_GPU_DIAGNOSTICS
        GpuCheckButton.IsVisible = OperatingSystem.IsWindows();
#endif
#if FORGE_EDITOR_TEST
        Opened += RunSceneSmoke;
#endif
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")));
        // Subscribe after XAML initialization and language restoration.
        WelcomeLanguageSelector.SelectedIndex = EditorPreferences.LoadLanguage() == "en" ? 1 : 0;
        WelcomeLanguageSelector.SelectionChanged += OnLanguageSelectionChanged;
        SceneHierarchySearch.TextChanged += OnHierarchySearchChanged;
        InspectorSearch.TextChanged += OnInspectorSearchChanged;
        SceneHierarchySearch.TextChanged += (_, _) => StudioClearObjectFilter.IsVisible = !string.IsNullOrEmpty(SceneHierarchySearch.Text);
        InspectorSearch.TextChanged += (_, _) => RevealActiveStudioFilter();
        InspectorFavoritesOnly.IsCheckedChanged += (_, _) => RevealActiveStudioFilter();
        SpriteAssetsList.SelectionChanged += OnSpriteAssetSelectionChanged;
        SpriteAssetSearch.TextChanged += OnSpriteAssetSearchChanged;
        AnimationFrameList.SelectionChanged += OnAnimationFrameSelectionChanged;
        AnimationClipList.SelectionChanged += OnAnimationClipSelectionChanged;
        PrefabFilesList.SelectionChanged += OnPrefabSelectionChanged;
        DecorMode.SelectionChanged += (_, _) => UpdateDecorFields();
        ProjectNameInput.TextChanged += OnLauncherNameChanged;
        RecentProjectsList.ItemsSource = _recentProjectItems;
        ConfigureStudioLauncher();
        RefreshRecentProjects();
        SetProjectOpenState(false);
        TemplateDemoOption.IsEnabled = BundledTemplate("2D-Demo") != null;
        TemplateAdventureOption.IsEnabled = BundledTemplate("Adventure") != null;
        TemplateCameraOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateDecorOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateGraphDecorOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateTileMapOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateParticleOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateGardenOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateNightGardenOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateAnimationLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateRouteLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateDialogueLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateInteractionLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateSessionLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateQuestLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateVaultEscapeOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateRecoveryStationOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateTimedRelayOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateExpeditionPassOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateBranchExpeditionOption.IsEnabled = TemplateDemoOption.IsEnabled;
        TemplateUserCSharpLabOption.IsEnabled = TemplateDemoOption.IsEnabled;
        // Box2D example directory is packaged only in the experimental physics build.
        TemplateContactOption.IsEnabled = TemplateDemoOption.IsEnabled && BundledTemplate("Box2D") is not null;
        TemplateRayOption.IsEnabled = TemplateContactOption.IsEnabled;
        TemplateAreaOption.IsEnabled = TemplateContactOption.IsEnabled;
        TemplateJointOption.IsEnabled = TemplateContactOption.IsEnabled;
        TemplateMotionOption.IsEnabled = TemplateContactOption.IsEnabled;
        // ComboBox items can be detached until the first drop-down opening.
        StarterQuestLab.IsVisible = TemplateQuestLabOption.IsEnabled;
        StarterVaultEscape.IsVisible = TemplateVaultEscapeOption.IsEnabled;
        StarterDialogueLab.IsVisible = TemplateDialogueLabOption.IsEnabled;
        StarterTitle.IsVisible = StarterHint.IsVisible = TemplateDemoOption.IsEnabled;
        StarterGuide.IsVisible = !TemplateDemoOption.IsEnabled;
        ProjectTemplateChoice.SelectionChanged += (_, _) => RefreshTemplateSummary();
        RefreshTemplateSummary();
        Log("Project Forge editor started.");
    }

    /// <summary>
    /// Prompts for a project name and parent folder, then creates the starter project.
    /// </summary>
    private async void OnNewProjectClick(object? sender, RoutedEventArgs e)
    {
        ClearWelcomeStatus();
        string entered = ProjectNameInput.Text ?? "";
        var projectName = entered.Trim();
        if (string.IsNullOrWhiteSpace(projectName))
        {
            _welcomeNameErrorInput = entered;
            SetStatus("Enter a project name first.", warning: true);
            return;
        }
        try { ProjectService.ValidateNewProjectName(projectName); }
        catch (ArgumentException)
        {
            _welcomeNameErrorInput = entered;
            SetStatus(EditorLocalization.Get("LauncherProjectInvalidName"), warning: true);
            return;
        }

        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = EditorLocalization.Get("CreateProjectFolder"),
                AllowMultiple = false
            });

            var parent = folders.FirstOrDefault();
            if (parent is null)
            {
                return;
            }

            bool cameraExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 3;
            bool decorExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 4;
            bool contactExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 5;
            bool rayExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 6;
            bool areaExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 7;
            bool jointExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 8;
            bool motionExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 9;
            bool graphDecorExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 10;
            bool tileMapExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 11;
            bool particleExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 12;
            bool gardenExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 13;
            bool lab3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 15;
            bool physicsLab3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 16;
            bool rayLab3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 17;
            bool sphereLab3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 18;
            bool graphDecor3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 21;
            bool characterLab3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 20;
            bool sensorLab3D = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem {Name:"Template3DSensorLabOption"};
            bool collisionFilterLab3D = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem {Name:"Template3DCollisionFilterLabOption"};
            bool persistentContactLab3D = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem {Name:"Template3DPersistentContactLabOption"};
            bool contactLab3D = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 19;
            bool nightGardenExample = _currentProject is null && ProjectTemplateChoice.SelectedIndex == 14;
            bool animationLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateAnimationLabOption" };
            bool routeLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateRouteLabOption" };
            bool dialogueLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateDialogueLabOption" };
            bool interactionLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateInteractionLabOption" };
            bool sessionLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateSessionLabOption" };
            bool questLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateQuestLabOption" };
            bool vaultEscape = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateVaultEscapeOption" };
            bool recoveryStation = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateRecoveryStationOption" };
            bool timedRelay = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateTimedRelayOption" };
            bool branchExpedition = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateBranchExpeditionOption" };
            bool expeditionPass = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateExpeditionPassOption" };
            bool userCSharpLab = _currentProject is null && ProjectTemplateChoice.SelectedItem is ComboBoxItem { Name: "TemplateUserCSharpLabOption" };
            if ((contactExample || rayExample || areaExample || jointExample || motionExample) && BundledTemplate("Box2D") is null)
                throw new NotSupportedException(EditorLocalization.Get("PhysicsBuildRequired"));
            var template = animationLab || routeLab || dialogueLab || interactionLab || sessionLab || questLab || userCSharpLab || vaultEscape || recoveryStation || timedRelay || expeditionPass || branchExpedition ? BundledTemplate("2D-Demo") : _currentProject is null ? ProjectTemplateChoice.SelectedIndex switch
            {
                1 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14 => BundledTemplate("2D-Demo"),
                2 => BundledTemplate("Adventure"),
                _ => null
            } : null;
            if (_currentProject is null && ProjectTemplateChoice.SelectedIndex > 0 && !lab3D && !physicsLab3D && !rayLab3D && !sphereLab3D && !contactLab3D && !persistentContactLab3D && !collisionFilterLab3D && !sensorLab3D && !characterLab3D && !graphDecor3D && template is null)
                throw new IOException(EditorLocalization.Get("TemplateUnavailable"));
            // Capture the exact launcher option used for this creation, before the optional dialogue draft.
            string? starterId = _currentProject is null ? (ProjectTemplateChoice.SelectedItem as ComboBoxItem)?.Name : null;
            DialogueLabCopy? dialogueCopy = null;
            if (dialogueLab)
            {
                dialogueCopy = await new DialogueLabCopyWindow(DialogueLabCopy.Default()).ShowDialog<DialogueLabCopy?>(this);
                if (dialogueCopy is null) return; // Closing the draft never creates any project files.
            }
            var project = await OpenCreatedProjectAsync(() => sensorLab3D
                ? _projectService.Create3DSensorLabAsync(parent.Path.LocalPath,projectName)
                : collisionFilterLab3D
                ? _projectService.Create3DCollisionFilterLabAsync(parent.Path.LocalPath,projectName)
                : persistentContactLab3D
                ? _projectService.Create3DPersistentContactLabAsync(parent.Path.LocalPath,projectName)
                : graphDecor3D
                ? _projectService.Create3DGraphDecorAsync(parent.Path.LocalPath,projectName)
                : characterLab3D
                ? _projectService.Create3DCharacterLabAsync(parent.Path.LocalPath,projectName)
                : contactLab3D
                ? _projectService.Create3DContactLabAsync(parent.Path.LocalPath,projectName)
                : sphereLab3D
                ? _projectService.Create3DSphereLabAsync(parent.Path.LocalPath,projectName)
                : rayLab3D
                ? _projectService.Create3DRayLabAsync(parent.Path.LocalPath,projectName)
                : physicsLab3D
                ? _projectService.Create3DPhysicsLabAsync(parent.Path.LocalPath,projectName)
                : lab3D
                ? _projectService.Create3DLabAsync(parent.Path.LocalPath, projectName)
                : template is null
                ? _projectService.CreateAsync(parent.Path.LocalPath, projectName)
                : _projectService.CreateFromTemplateAsync(parent.Path.LocalPath, projectName, template, cameraExample, decorExample, contactExample, rayExample, areaExample, jointExample, motionExample, graphDecorExample, tileMapExample, particleExample, gardenExample, nightGardenExample, animationLab, routeLab, dialogueLab, dialogueCopy, interactionLab, sessionLab, questLab, userCSharpLab, vaultEscape, recoveryStation, timedRelay, expeditionPass, branchExpedition), starterId, dialogueCopy);
            if (project is null) return;
            _recentProjects.Add(project.Name, project.ProjectFilePath, project.ProjectId);
            RefreshRecentProjects();
            Log($"Created project: {project.Name}");
        }
        catch (Exception exception)
        {
            ReportLauncherProjectError("Could not create project", exception);
        }
    }

    /// <summary>Returns only bundled example directories beside the installed Editor folder.</summary>
    private static string? BundledTemplate(string name)
    {
        if (name is not ("2D-Demo" or "Adventure" or "Box2D")) return null;
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Examples", name));
        return File.Exists(Path.Combine(path, "Project.forgeproj")) ? path : null;
    }

    /// <summary>
    /// Opens a .forgeproj manifest selected through the platform file picker.
    /// </summary>
    private async void OnOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        ClearWelcomeStatus();
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = EditorLocalization.Get("ButtonOpenProject"),
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType(EditorLocalization.Get("OpenProjectFileType"))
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

            await OpenProjectPathAsync(selected.Path.LocalPath);
        }
        catch (Exception exception)
        {
            ReportLauncherProjectError("Could not open project", exception);
        }
    }

    /// <summary>
    /// Saves the active project manifest and its current scene document.
    /// </summary>
    private async void OnSaveProjectClick(object? sender, RoutedEventArgs e)
    {
        if (!_switching && !_confirming && !_dragEntityId.HasValue) await SaveCurrentAsync();
    }

    /// <summary>
    /// Returns the editor to its project-less welcome state.
    /// </summary>
    private async void OnCloseProjectClick(object? sender, RoutedEventArgs e)
    {
        if (!await CanLeaveAsync()) return;
        ResetResourceViews();
        StopRuntime();
        SceneCanvas.Children.Clear();
        CameraGuideCanvas.Children.Clear();
        ClearSpriteCache();
        ClearObjectClipboard();
        _currentProject = null;
        ClearStarterGuide();
        ClearPinnedInspector();
        ResetHistory();
        _savedScene = null;
        _savedSceneRevision = null;
        _currentScene = null;
        _selectedEntityId = null;
        _dragEntityId = null;
        SetProjectOpenState(false);
        ProjectNameText.Text = EditorLocalization.Get("NoProjectOpen");
        ProjectPathText.Text = EditorLocalization.Get("StartProjectHint");
        RunPreviewButton.IsEnabled = false;
        ProjectFilesList.ItemsSource = Array.Empty<string>();
        RefreshSpriteAssets();
        PrefabNameInput.Text = "";
        RefreshPrefabs();
        await RefreshSceneListAsync();
        RefreshHierarchy();
        SetStatus("Project closed.");
        Log("Project closed.");
    }

    /// <summary>Handles language changes on the welcome screen.</summary>
    private void OnLanguageSelectionChanged(object? sender, SelectionChangedEventArgs e) { if (_changingLanguage || WelcomeLanguageSelector.SelectedItem is not ComboBoxItem item || item.Tag is not string language) return; ApplyLanguage(language); }
    /// <summary>Switches the interface to Russian from Settings.</summary>
    private static readonly string SchemePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ProjectForge", "editor-scheme.txt");

    /// <summary>Publish shared shell brushes without changing authored scene or game HUD colors.</summary>
    private void ApplyEditorScheme(string key)
    {
        if (Application.Current is not { } app) return;
        string[] names = ["ForgeAccent","ForgePaper","ForgeTop","ForgeCard","ForgeLine","ForgeControl","ForgeHover","ForgeSelection"];
        string[] palette = key switch
        {
            "SchemeIce" => ["#84CEFF","#0D1726","#14283D","#1C334B","#345574","#233E5B","#345A7F","#244E71"],
            "SchemeMint" => ["#75E2BF","#0D191B","#182C2E","#1D3536","#345655","#264342","#375F5B","#245449"],
            "SchemeLavender" => ["#D2AEFF","#171421","#261F35","#302941","#514261","#3B314D","#57456F","#493465"],
            _ => ["#FFC070","#111620","#1D2330","#232A35","#353F4E","#2B3442","#3C495C","#493A29"]
        };
        for(int i=0;i<names.Length;i++)app.Resources[names[i]]=new SolidColorBrush(Color.Parse(palette[i]));
        app.Resources["ForgeRail"]=new SolidColorBrush(Color.Parse(palette[2]));
        foreach(var item in EditorSchemeMenu.Items.OfType<MenuItem>())
        {
            bool active=Equals(item.Tag,key);
            item.Icon=new TextBlock{Text=active?"✓":"●",Foreground=active?Brushes.White:Brushes.Gray};
        }
    }

    /// <summary>Ignore obsolete or unreadable preferences and keep the original amber default.</summary>
    private void RestoreEditorScheme()
    {
        string key="SchemeAmber";
        try
        {
            if(File.Exists(SchemePath)&&File.ReadAllText(SchemePath).Trim() is string saved&&
                EditorSchemeMenu.Items.OfType<MenuItem>().Any(item=>Equals(item.Tag,saved)))key=saved;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Debug.WriteLine(ex);}
        ApplyEditorScheme(key);
    }

    /// <summary>Store the editor preference separately from project files and language settings.</summary>
    private void OnEditorSchemeClick(object? sender,RoutedEventArgs args)
    {
        if(sender is not MenuItem {Tag:string key})return;
        ApplyEditorScheme(key);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SchemePath)!);
            var temp=SchemePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,key);
            File.Move(temp,SchemePath,true);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){SetStatus(ex.Message,warning:true);}
    }
    private void OnRussianLanguageClick(object? sender, RoutedEventArgs e) => ApplyLanguage("ru");
    /// <summary>Switches the interface to English from Settings.</summary>
    private void OnEnglishLanguageClick(object? sender, RoutedEventArgs e) => ApplyLanguage("en");
    /// <summary>Applies and persists a language choice independently of the active project.</summary>
    private void ApplyLanguage(string language) { ClearWelcomeStatus(); CloseFloatingResourceBrowser(); ReleaseResourceDock(); EditorPreferences.SaveLanguage(language); EditorLocalization.Apply(language); RefreshTemplateSummary(); UpdateResourceDock(_layoutOpen && !_focusScene && !_bottomPanelCollapsed && _layout.ResourceTab); RefreshBottomPanelToggle(OutputPanelBorder.IsVisible); RefreshWorkspaceShortcutLabels(); RefreshWorkspaceProfileMenu(); RefreshBuildBadge(); RefreshInspectorHints(); RefreshEditorHints(); RefreshParameterMenu(_currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId)); RefreshGridMenu(); _changingLanguage = true; WelcomeLanguageSelector.SelectedIndex = language == "en" ? 1 : 0; _changingLanguage = false; if (ProjectNameInput.Text is "My First Game" or "Моя первая игра" or "") ProjectNameInput.Text = EditorLocalization.Get("DefaultProjectName"); if (_runtimeService is not null) PauseRuntimeButton.Content = EditorLocalization.Get(_runtimePaused ? "ButtonResume" : "ButtonPause"); _runtimePreview?.ApplyLanguage(); _hierarchyTreeTemplate = null; RefreshHierarchy(selectionIds: SelectedIds()); RefreshPrefabFileActions(); ApplySpriteFilter((SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath); }
    /// <summary>Shows only the project launcher until a project is opened.</summary>
    private void SetProjectOpenState(bool open)
    {
        ClearWelcomeStatus();
        SceneHierarchySearch.Text = "";
        _refreshingAssets = true;
        SpriteAssetSearch.Text = "";
        _refreshingAssets = false;
        CancelSpritePlacement();
        bool leavingLauncher = WelcomePanel.IsVisible;
        WelcomePanel.IsVisible = !open;
        ProjectWorkspace.IsVisible = open;
        MenuBarBorder.IsVisible = open;
        ToolbarBorder.IsVisible = open;
        StudioToolStrip.IsVisible = open;
        if (open && leavingLauncher) WindowState = WindowState.Maximized;
        else if (!open && WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        ProjectHierarchyPanel.IsVisible = open;
        ForgeInspectorDock.IsVisible = open;
        OutputPanelBorder.IsVisible = open;
        StatusBarBorder.IsVisible = open;
        ResetLeftRail(studio: open);
        ConfigurePanels(open);
    }
    /// <summary>Reloads the persisted recent-project list.</summary>
    private void RefreshRecentProjects()
    {
        _studioRecent = _recentProjects.Load().ToArray();
        RecentFilter.Text = "";
        FilterStudioRecent();
    }

    /// <summary>Focuses and selects the project name from the launcher sidebar.</summary>
    private void OnFocusNew(object? sender, RoutedEventArgs args)
    {
        ProjectNameInput.Focus();
        ProjectNameInput.SelectAll();
    }

    /// <summary>Moves keyboard focus to the most recently opened project.</summary>
    private void OnFocusRecent(object? sender, RoutedEventArgs args)
    {
        if (_studioRecent.Length == 0) { OnOpenProjectClick(sender, args); return; }
        if (_recentProjectItems.Count == 0) { RecentFilter.Focus(); RecentFilter.SelectAll(); return; }
        RecentProjectsList.SelectedIndex = 0;
        RecentProjectsList.Focus();
        RecentProjectsList.ScrollIntoView(_recentProjectItems[0]);
    }
    /// <summary>Open the chosen manifest; a known recent shortcut additionally identifies its project UUID.
    /// An explicit file-picker choice may intentionally open a different project at the same path.</summary>
    private async Task OpenProjectPathAsync(string path, Guid? expectedProjectId = null)
    {
        var project = await SwitchAsync(async () =>
        {
            var opened = await _projectService.OpenAsync(path);
            if (expectedProjectId is Guid expected && expected != Guid.Empty && opened.ProjectId != expected)
                throw new ForgeWriteConflictException("RecentProjectIdentityChanged");
            // ShowProjectAsync also reopens and compares this UUID before replacing the workspace.
            return opened;
        });
        if (project is null) return;
        _recentProjects.Add(project.Name, project.ProjectFilePath, project.ProjectId);
        RefreshRecentProjects();
        Log($"Opened project: {project.Name}");
    }

    /// <summary>Opens the currently selected recent project, preserving an outdated shortcut on identity mismatch.</summary>
    private async Task OpenRecentProjectAsync()
    {
        ClearWelcomeStatus();
        if (RecentProjectsList.SelectedItem is not RecentProjectEntry recent) return;
        try { await OpenProjectPathAsync(recent.ProjectFilePath, recent.ProjectId); }
        catch (ForgeWriteConflictException error) when (error.Explanation == "RecentProjectIdentityChanged")
        {
            ReportError(EditorLocalization.Get("CouldNotOpenRecent"), error);
        }
        catch (Exception exception)
        {
            ReportLauncherProjectError(EditorLocalization.Get("CouldNotOpenRecent"), exception);
            RefreshRecentProjects();
        }
    }
    /// <summary>Opens a recent project using the welcome screen button.</summary>
    private async void OnOpenRecentProjectClick(object? sender, RoutedEventArgs e) => await OpenRecentProjectAsync();
    /// <summary>Opens a recent project when its list item is double-clicked.</summary>
    private async void OnRecentProjectDoubleClick(object? sender, Avalonia.Input.TappedEventArgs e) => await OpenRecentProjectAsync();
    /// <summary>Removes a recent shortcut without deleting project files.</summary>
    private void OnRemoveRecentProjectClick(object? sender, RoutedEventArgs e) { if (RecentProjectsList.SelectedItem is RecentProjectEntry item) { _recentProjects.Remove(item.ProjectFilePath); RefreshRecentProjects(); } }
    private bool _deletingRecent;

    /// <summary>Confirm the exact known project and directory; never reuse an old confirmation for a changed manifest.</summary>
    private async void OnDeleteRecentProjectClick(object? sender, RoutedEventArgs e)
    {
        if (_deletingRecent || _currentProject is not null || _switching ||
            RecentProjectsList.SelectedItem is not RecentProjectEntry item) return;
        _deletingRecent = true;
        ClearWelcomeStatus();
        try
        {
            if (item.ProjectId is not Guid projectId || projectId == Guid.Empty)
            {
                SetStatus(EditorLocalization.Get("DeleteProjectReopen"), warning: true);
                return;
            }
            var snapshot = await ProjectService.InspectRecentDeletionAsync(item.ProjectFilePath, projectId);
            if (_currentProject is not null || _switching || !ReferenceEquals(RecentProjectsList.SelectedItem, item)) return;
            var directory = Path.GetDirectoryName(snapshot.ProjectFilePath)!;
            var dialog = new Window
            {
                Title = EditorLocalization.Get("DeleteProjectTitle"), Width = 600, Height = 330,
                MinWidth = 490, MinHeight = 260, WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var stack = new StackPanel { Spacing = 12 };
            stack.Children.Add(new TextBlock { Text = EditorLocalization.Format("DeleteProjectMessage", snapshot.Name), TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Brushes.White });
            stack.Children.Add(new TextBlock { Text = EditorLocalization.Get("DeleteProjectDirectory"), Foreground = Brushes.White });
            stack.Children.Add(new TextBlock { Name = "DeleteProjectPath", Text = directory, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Brushes.White });
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Spacing = 8 };
            var cancel = new Button { Name = "DeleteProjectCancel", IsCancel = true, Content = EditorLocalization.Get("Cancel"), MinWidth = 90 };
            var remove = new Button { Name = "DeleteProjectConfirm", Content = EditorLocalization.Get("DeletePermanently"), MinWidth = 130, Background = new SolidColorBrush(Color.Parse("#7B3030")) };
            cancel.Click += (_, _) => dialog.Close(false); remove.Click += (_, _) => dialog.Close(true);
            row.Children.Add(cancel); row.Children.Add(remove);
            var layout = new DockPanel { Margin = new Thickness(18), LastChildFill = true };
            row.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(row, Dock.Bottom);
            layout.Children.Add(row);
            layout.Children.Add(StudioDialog.Section(EditorLocalization.Get("DeleteProjectTitle"),new ScrollViewer { Content = stack }));
            dialog.Content = layout;
            dialog.Opened += (_, _) => cancel.Focus();
            if (await dialog.ShowDialog<bool>(this) != true) return;
            if (_currentProject is not null || _switching || !ReferenceEquals(RecentProjectsList.SelectedItem, item))
                throw new ForgeWriteConflictException("DeleteProjectChanged");
            // The modal has closed; don't permit another launcher action during the final verification/delete.
            IsEnabled = false;
            try { await ProjectService.DeleteConfirmedRecentAsync(snapshot); }
            finally { IsEnabled = true; }
            _recentProjects.Remove(snapshot.ProjectFilePath);
            RefreshRecentProjects();
            SetStatus(EditorLocalization.Get("DeleteProjectDone"));
        }
        catch (ForgeWriteConflictException exception)
        {
            ReportError(EditorLocalization.Get("CouldNotDeleteProject"), exception);
        }
        catch (Exception exception) { ReportLauncherProjectError(EditorLocalization.Get("CouldNotDeleteProject"), exception); }
        finally { _deletingRecent = false; }
    }

    /// <summary>
    /// Closes the desktop application.
    /// </summary>
    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Creates an EngineHost session, mirrors scene entity identities into an ECS World and starts the fixed-step loop.
    /// </summary>
    private void OnRunClick(object? sender, RoutedEventArgs e) => StartCurrentPreview(null);

    /// <summary>Starts the active scene (F5) or explicitly the authored project startup without switching editor documents.</summary>
    private void StartCurrentPreview(PreviewCheckpoint? checkpoint,bool fromStartup=false)
    {
        CancelSpritePlacement();
        if (_currentProject is null || _currentScene is null)
        {
            SetStatus("Open a project before starting preview.");
            return;
        }
        if (_runtimeService is not null || _boundPreviewBusy || _bindingBusy)
        {
            SetStatus("The runtime is already active.");
            return;
        }

        try
        {
            var project = _currentProject!;
            var scene = _currentScene!;
            var (catalog, graphs) = Task.Run(async () =>
            {
                if(fromStartup)await ProjectService.VerifyProjectRevisionAsync(project);
                var levels = await _projectService.LoadSceneCatalogAsync(project, scene);
                ProjectService.ValidateSceneTransitions(levels);
                var logic = await ProjectService.LoadSceneGraphsAsync(project, levels);
                return (levels, logic);
            }).GetAwaiter().GetResult();
            // The active draft remains in the catalogue. Choosing the startup level never switches or saves the editor.
            var launch=fromStartup?catalog.Single(level=>level.SceneId==project.DefaultScene):scene;
            if (SceneCSharpBehaviour.HasBindings(catalog))
            {
                if (checkpoint is not null) { SetStatus(EditorLocalization.Get("BoundCheckpointUnsupported")); return; }
                _ = StartBoundPreviewAsync(project, scene,launch.SceneId);
                return;
            }
            StartRuntimeLevel(launch, catalog, checkpoint, graphs,
                session: checkpoint is null ? ForgeSessionDefaults.CreateSession(project) : null);
            Log($"Started native ECS runtime for project: {_currentProject.Name}");
        }
        catch (Exception exception)
        {
            StopRuntime();
            ReportError("Could not start runtime preview", exception);
        }
    }

    /// <summary>Opens a runtime-only scene without switching or modifying the editor's active scene.</summary>
    private void StartRuntimeLevel(ForgeSceneManifest level, ForgeSceneManifest[] catalog, PreviewCheckpoint? checkpoint,
        Dictionary<Guid, SceneGraphAsset>? graphs, ProjectForge.VisualLogic.GraphSessionState? session = null, RuntimePreviewPlacement? placement = null, ForgeSceneManifest? launchScene = null,ProjectForge.Gameplay.SavedWorldObject[]? worldObjects=null)
    {
        if (SceneCSharpBehaviour.HasBindings(catalog)) throw new InvalidOperationException(EditorLocalization.Get("BoundCheckpointUnsupported"));
        var directory = Path.GetDirectoryName(_currentProject!.ProjectFilePath)!;
        _runtimeCatalog = catalog;
        _runtimeGraphs = graphs;
        _runtimeScene = level;
        _runtimeLaunchScene = launchScene ?? level;
        StartPreview(directory, level.Entities, false, checkpoint, level, session, placement: placement,worldObjects:worldObjects);
        if (_runtimePreview is not null)
        {
            _runtimePreview.RetryRequested += RestartGame;
            _runtimePreview.Title = EditorLocalization.Get("RuntimePreviewWindowTitle") + " · " + level.Name;
            _runtimePreview.SetAuthoredGameEnding(level);
        }
    }

    /// <summary>Switches at a fixed-step boundary, preserving F6 pause and explicit shared session values.</summary>
    private bool AdvanceRuntimeLevel()
    {
        var runtime = _runtimeService;
        if (runtime?.PendingScene is not Guid destination || _runtimeCatalog is not { } catalog) return false;
        var level = catalog.Single(scene => scene.SceneId == destination);
        bool paused = _runtimePaused;
        var graphs = _runtimeGraphs;
        var session = runtime.SessionState;
        var worldObjects=runtime.CaptureWorldObjects();
        var launchScene = _runtimeLaunchScene ?? _runtimeScene ?? level;
        var placement = CaptureRuntimePreviewPlacement();
        StopRuntime();
        StartRuntimeLevel(level, catalog, null, graphs, session, placement, launchScene,worldObjects);
        if (paused) OnPauseRuntimeClick(null, new RoutedEventArgs());
        return true;
    }

    /// <summary>
    /// Pauses or resumes the active native ECS simulation.
    /// </summary>
    private void OnPauseRuntimeClick(object? sender, RoutedEventArgs e)
    {
        if (_runtimeService is null || _runtimeTimer is null)
        {
            return;
        }

        try
        {
            if (!_runtimePaused)
            {
                _runtimeService.SetPaused(true);
                _runtimeTimer.Stop();
                _runtimePaused = true;
                PauseRuntimeButton.Content = EditorLocalization.Get("ButtonResume");
                StepRuntimeButton.IsEnabled = true;
                SetStatus("Runtime paused.");
                Log("Paused native ECS runtime.");
            }
            else
            {
                _runtimeService.SetPaused(false);
                _lastRuntimeTimestamp = _runtimeClock.Elapsed.TotalSeconds;
                _runtimeTimer.Start();
                _runtimePaused = false;
                PauseRuntimeButton.Content = EditorLocalization.Get("ButtonPause");
                StepRuntimeButton.IsEnabled = false;
                SetStatus("Runtime resumed.");
                Log("Resumed native ECS runtime.");
            }
            _runtimePreview?.SetPlaybackState(_runtimePaused);
            RefreshFirstProjectGuideContext();
        }
        catch (Exception exception)
        {
            StopRuntime();
            ReportError("Could not change runtime pause state", exception);
        }
    }

    /// <summary>
    /// Executes one fixed simulation step while the native World is paused and refreshes the preview.
    /// </summary>
    private void OnStepRuntimeClick(object? sender, RoutedEventArgs e)
    {
        if (_runtimeService is null || !_runtimePaused || _runtimeService.GameEnded)
        {
            return;
        }

        try
        {
            _runtimeService.Step();
            LogTriggerEvents(_runtimeService, 1);
            if (AdvanceRuntimeLevel()) return;
            _runtimeFixedStepCount++;
            _runtimePreview?.Render(_runtimeService.CaptureSnapshot(), 1.0 / 60);
            SetStatus("Runtime advanced by one fixed step.");
            Log("Executed one paused native ECS fixed step.");
        }
        catch (Exception exception)
        {
            StopRuntime();
            ReportError("Could not step native runtime", exception);
        }
    }

    /// <summary>
    /// Stops and disposes the active native runtime session.
    /// </summary>
    private void OnStopClick(object? sender, RoutedEventArgs e)
    {
        if (_runtimeService is null)
        {
            SetStatus("No runtime session is active.");
            return;
        }

        StopRuntime();
        SetStatus("Runtime stopped.");
        Log("Stopped native ECS runtime.");
    }

    /// <summary>
    /// Advances the native World from the preview frame clock and refreshes bounded runtime statistics.
    /// </summary>
    private void OnRuntimeTick(object? sender, EventArgs e)
    {
        if (_runtimeService is null || _runtimePaused || _runtimeService.GameEnded)
        {
            return;
        }

        var elapsed = _runtimeClock.Elapsed.TotalSeconds;
        var frameDelta = Math.Max(0, elapsed - _lastRuntimeTimestamp);
        _lastRuntimeTimestamp = elapsed;

        try
        {
            long updateStart = Stopwatch.GetTimestamp();
            var update = _runtimeService.Update(frameDelta);
            double updateMs = Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds;
            LogTriggerEvents(_runtimeService, update.StepsExecuted);
            if (AdvanceRuntimeLevel()) return;
            bool breakpoint = _runtimeService.LogicBreakpointHitThisAdvance && !_runtimeService.GameEnded;
            if (breakpoint)
            {
                OnPauseRuntimeClick(null, new RoutedEventArgs());
                if (_runtimeService is null) return;
                _runtimePreview?.ShowLogicBreakpointHit();
                SetStatus(EditorLocalization.Get("GraphBreakpointPaused"));
            }
            if (_runtimePreview?.IsVisible == true)
            {
                long viewStart = Stopwatch.GetTimestamp();
                _runtimePreview.Render(_runtimeService.CaptureSnapshot(), update.StepsExecuted / 60.0, frameTick: true, frameTimestamp: updateStart);
                _runtimePreview.RecordFrameWork(updateMs, Stopwatch.GetElapsedTime(viewStart).TotalMilliseconds);
            }
            _runtimeFrameCount++;
            _runtimeFixedStepCount += update.StepsExecuted;
            if (!breakpoint && elapsed - _lastRuntimeStatusTimestamp >= 1.0)
            {
                SetStatus($"ECS runtime active — frames: {_runtimeFrameCount}, fixed steps: {_runtimeFixedStepCount}");
                _lastRuntimeStatusTimestamp = elapsed;
            }
        }
        catch (Exception exception)
        {
            StopRuntime();
            ReportError("Native runtime update failed", exception);
        }
    }

    /// <summary>Closing the owned preview ends the simulation and makes F5 available again.</summary>
    private void OnPreviewClosed(object? sender, EventArgs args)
    {
        if (!ReferenceEquals(sender, _runtimePreview)) return;
        _runtimePreview = null;
        StopRuntime();
        SetStatus(EditorLocalization.Get("PreviewClosed"));
    }

    /// <summary>
    /// Stops the timer, disposes native resources and restores project-dependent toolbar state.
    /// </summary>
    private void StopRuntime()
    {
        if (_runtimeTimer is not null)
        {
            _runtimeTimer.Stop();
            _runtimeTimer.Tick -= OnRuntimeTick;
            _runtimeTimer = null;
        }

        var preview = _runtimePreview;
        _runtimePreview = null;
        if (preview is not null)
        {
            preview.RetryRequested -= RestartGame;
            preview.Closed -= OnPreviewClosed;
            preview.PauseRequested -= OnPauseRuntimeClick;
            preview.StepRequested -= OnStepRuntimeClick;
            preview.Close();
        }
        _runtimeService?.Dispose();
        _runtimeService = null;
        _runtimeScene = null;
        _runtimeLaunchScene = null;
        _runtimeCatalog = null;
        _runtimeGraphs = null;
        CleanupGpuCheck();
        _runtimeClock.Reset();
        _runtimePaused = false;
        PauseRuntimeButton.Content = EditorLocalization.Get("ButtonPause");
        PauseRuntimeButton.IsEnabled = false;
        StepRuntimeButton.IsEnabled = false;
        StopRuntimeButton.IsEnabled = false;
        RunPreviewButton.IsEnabled = _currentProject is not null;
        SetProjectStartSceneButton.IsEnabled = _currentProject is not null;
        RenameSceneButton.IsEnabled = _currentProject is not null;
        SceneArchiveButton.IsEnabled = _currentProject is not null;
        RefreshFirstProjectGuideContext();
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

        var entity = CreateSceneEntity(EditorLocalization.Format("NewEntity", _currentScene.Entities.Length + 1));

        RememberScene();
        _currentScene = _currentScene with
        {
            Entities = _currentScene.Entities.Append(entity).ToArray()
        };

        RefreshHierarchy(entity.Id);
        Log(EditorLocalization.Format("EntityAdded", entity.Name));
        SetStatus(EditorLocalization.Format("EntityAdded", entity.Name));
    }

    /// <summary>
    /// Deletes the selected object and detaches its direct children from the removed parent.
    /// </summary>
    private void OnDeleteObjectClick(object? sender, RoutedEventArgs e)
    {
        if (ProtectedSelection()) return;
        var removedIds = SelectedIds().ToHashSet();
        if (_currentScene is null || removedIds.Count == 0 || _dragEntityId.HasValue ||
            _switching || _confirming || _saving)
        {
            return;
        }
        RememberScene();
        if (ScenePlayer.Read(_currentScene).Id is Guid player && removedIds.Contains(player))
            _currentScene = new ScenePlayer(null, ScenePlayer.DefaultSpeed).Write(_currentScene);
        if (SceneCamera.Read(_currentScene).Target is Guid camera && removedIds.Contains(camera))
            _currentScene = SceneCamera.Default.Write(_currentScene);
        _currentScene = _currentScene with
        {
            Entities = SceneDistanceJoint2D.Prune(_currentScene.Entities
                .Where(entity => !removedIds.Contains(entity.Id))
                .Select(entity => entity.ParentId is Guid parent && removedIds.Contains(parent) ? entity with { ParentId = null } : entity)
                .ToArray())
        };
        RefreshHierarchy();
        SetStatus(EditorLocalization.Format("GroupDeleted", removedIds.Count));
    }

    /// <summary>
    /// Applies the edited name to the selected scene object.
    /// </summary>
    private void OnApplyObjectNameClick(object? sender, RoutedEventArgs e)
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null || ProtectedSelection()) return;
        if (_currentScene is null || !_selectedEntityId.HasValue)
        {
            SetStatus("Select an object before editing its name.");
            return;
        }

        var newName = SelectedObjectNameInput.Text?.Trim() ?? "";
        if (!GroupRenamePlan.ValidName(newName))
        {
            SetStatus(EditorLocalization.Get("GroupRenameInvalidName"));
            return;
        }

        var selectedId = _selectedEntityId.Value;
        if (_currentScene.Entities.FirstOrDefault(entity => entity.Id == selectedId) is not { } target ||
            target.Name == newName) return;
        RememberScene();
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
    private void OnObjectEnabledClick(object? sender, RoutedEventArgs e) =>
        SetSingleObjectRuntimeEnabled(ObjectEnabledInput.IsChecked == true);

    /// <summary>
    /// Parses and applies the inspector's position, rotation and scale values to the selected object.
    /// </summary>
    private void OnApplyTransformClick(object? sender, RoutedEventArgs e)
    {
        if (!TryInspectorTransformTarget(true, out _, out var entity, out var identity)) return;
        if (!TryReadTransformInputs(ForgeSceneTransform2D.Read(entity), out var transform))
        {
            SetStatus(EditorLocalization.Get("InspectorTransformInvalid"));
            return;
        }
        ApplyInspectorTransform(identity, transform, InspectorTransformPart.All);
    }

    /// <summary>
    /// Updates the inspector whenever the selected hierarchy object changes.
    /// </summary>
    private void OnHierarchySelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_refreshingHierarchy) return;
        var scene = _currentScene;
        var project = _currentProject;
        long spriteRevision = _spriteCacheRevision;
        Guid? previousSingle = _selectedEntityId;
        var previousGroup = _groupSelection;
        ApplySelectedEntities(SceneHierarchyList.SelectedItems!.OfType<ForgeSceneEntity>().ToArray());
        if (!ReferenceEquals(scene, _currentScene) || !ReferenceEquals(project, _currentProject) ||
            spriteRevision != _spriteCacheRevision || !TryRefreshHierarchySelectionMarkers(previousSingle, previousGroup))
            RenderScene();
    }

    /// <summary>Synchronizes every inspector control with one selected scene entity.</summary>
    private void UpdateSelectedEntityInspector(ForgeSceneEntity entity)
    {
        RefreshParameterMenu(entity);
        RefreshCSharpBindingInspector(entity);
        SelectedObjectNameInput.Text = entity.Name;
        SelectedObjectNameInput.IsEnabled = ApplyObjectNameButton.IsEnabled = !_fixedObjects.Contains(entity.Id);
        RefreshSingleRuntimeControls(entity);
        SelectedObjectIdText.Text = entity.Id.ToString();
        UpdateTransformInspector(ForgeSceneTransform2D.Read(entity));
        RefreshCollider(entity);
        UpdateSpriteInspector(entity);
        RefreshSpriteWorldSize(entity);
        RefreshAnimationInspector(entity);
        RefreshDecorBehaviour(entity);
        RefreshSpritePresentation(entity);
        RefreshParticleEmitter(entity);
        RefreshTriggerZone(entity);
        RefreshLighting(entity);
        UpdatePrefabInspector(entity);
        RefreshPlayer();
        RefreshCamera();
    }

    /// <summary>Clears inspector fields and disables editing when no object is selected.</summary>
    private void ClearSelectedEntityInspector()
    {
        _selectedEntityId = null;
        RefreshParameterMenu(null);
        RefreshCSharpBindingInspector(null);
        SelectedObjectNameInput.Text = "";
        SelectedObjectNameInput.IsEnabled = false;
        ApplyObjectNameButton.IsEnabled = false;
        ObjectEnabledInput.IsEnabled = false;
        ObjectEnabledInput.IsChecked = true;
        SelectedObjectIdText.Text = EditorLocalization.Get("NothingSelected");
        SetTransformInspectorEnabled(false);
        RefreshCollider(null);
        UpdateSpriteInspector(null);
        RefreshSpriteWorldSize(null);
        RefreshAnimationInspector(null);
        RefreshDecorBehaviour(null);
        RefreshSpritePresentation(null);
        RefreshParticleEmitter(null);
        RefreshTriggerZone(null);
        RefreshLighting(null);
        UpdatePrefabInspector(null);
        RefreshPlayer();
        RefreshCamera();
    }


    /// <summary>
    /// Clears the current object selection when the user clicks empty viewport space.
    /// </summary>
    private async void OnSceneCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _isPanning || _marquee is not null) return;
        var properties = e.GetCurrentPoint(SceneCanvas).Properties;
        if (properties.IsRightButtonPressed)
        {
            if (_prefabPlacement is not null) { CancelPrefabPlacement(); SetStatus(EditorLocalization.Get("PrefabPlacementCancelled")); }
            else if (_placementAsset is not null || _spritePickerMode) CancelSpritePlacement();
            else ShowLayerMenu(e.GetPosition(SceneCanvas), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            e.Handled = true;
            return;
        }
        if (properties.IsMiddleButtonPressed)
        {
            if (_brushStroke is not null) CancelSpritePlacement();
            PrefabPlacementCanvas.Children.Clear();
            _isPanning = true;
            _panStartPointer = e.GetPosition(SceneCanvas);
            _panStartOffset = _cameraOffset;
            e.Pointer.Capture(SceneCanvas);
            e.Handled = true;
            return;
        }
        if (!properties.IsLeftButtonPressed) return;
        SceneCanvas.Focus();
        var point = e.GetPosition(SceneCanvas);
        if (_prefabPlacement is not null)
        {
            e.Handled = true;
            await CommitPrefabPlacementAsync(point, _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }
        if (_spritePickerMode)
        {
            PickSceneSprite(point);
            e.Handled = true;
            return;
        }
        if (_brushMode)
        {
            if (BeginBrushStroke(point))
            {
                _brushPointer = e.Pointer;
                e.Pointer.Capture(SceneCanvas);
            }
            e.Handled = true;
            return;
        }
        if (TryPlaceSprite(point, _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift), e.KeyModifiers.HasFlag(KeyModifiers.Control)))
        {
            e.Handled = true;
            return;
        }
        var selected = _currentScene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId && CanPick(item.Id));
        var hitFrame = CreateHitTestFrame(_currentScene.Entities.Length);
        var hit = SceneSpritePresentation.DrawOrder(_currentScene.Entities, SceneDepthSort.Read(_currentScene)).Reverse().FirstOrDefault(item => CanPick(item.Id) && IsPointInsideEntityMarker(item, point, hitFrame));
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (hit is not null) ToggleSelection(hit.Id);
            else
            {
                StartBox(point, true);
                _captured = e.Pointer;
                e.Pointer.Capture(SceneCanvas);
            }
            e.Handled = true;
            return;
        }
        // Resolve the explicit Studio mode before starting the existing immutable drag transaction.
        var (entity, tool) = ResolveStudioDrag(selected, hit, point);
        if (entity is null)
        {
            StartBox(point, false);
            _captured = e.Pointer;
            e.Pointer.Capture(SceneCanvas);
            e.Handled = true;
            return;
        }
        if (!IsSelected(entity.Id))
            RefreshHierarchy(entity.Id);
        if (tool is not DragTool gesture || ProtectedSelection()) { e.Handled = true; return; }
        BeginTransform(entity, point, gesture);
        _captured = e.Pointer;
        e.Pointer.Capture(SceneCanvas);
        e.Handled = true;
    }

    /// <summary>Hit-tests scene markers in reverse render order, including imported sprites.</summary>
    private bool IsPointInsideEntityMarker(ForgeSceneEntity entity, Point point, SceneSpriteFrame? frame = null)
    {
        var transform = ForgeSceneTransform2D.Read(entity);
        var size = MarkerSize(entity, transform, frame, HitMarkerSprite(entity,frame));
        var width = size.Width;
        var height = size.Height;
        var centerX = ScreenCenter(transform).X;
        var centerY = ScreenCenter(transform).Y;
        var radians = -transform.RotationDegrees * Math.PI / 180.0;
        var dx = point.X - centerX;
        var dy = point.Y - centerY;
        var localX = dx * Math.Cos(radians) - dy * Math.Sin(radians);
        var localY = dx * Math.Sin(radians) + dy * Math.Cos(radians);
        const double padding = 5;
        return Math.Abs(localX) <= width / 2 + padding && Math.Abs(localY) <= height / 2 + padding;
    }

    /// <summary>
    /// Moves the currently dragged object while preserving its original transform as the drag baseline.
    /// </summary>
    private void OnSceneCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_brushStroke is not null)
        {
            if (e.Pointer == _brushPointer) ExtendBrushStroke(e.GetPosition(SceneCanvas));
            e.Handled = true;
            return;
        }
        if (_marquee is not null)
        {
            UpdateBox(e.GetPosition(SceneCanvas));
            e.Handled = true;
            return;
        }
        if (_prefabPlacement is not null && !_isPanning) UpdatePrefabPlacementGhost(e.GetPosition(SceneCanvas), _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        if (_placementAsset is not null && !_isPanning)
            UpdatePlacementGhost(e.GetPosition(SceneCanvas), _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        if (_isPanning)
        {
            _cameraOffset = _panStartOffset + (e.GetPosition(SceneCanvas) - _panStartPointer);
            if (!TryPanPlainScene()) RenderScene();
            e.Handled = true;
            return;
        }
        if (!_dragEntityId.HasValue || _currentScene is null)
        {
            return;
        }

        PreviewTransform(e.GetPosition(SceneCanvas), (_snapAlways && _tool == DragTool.Move) || e.KeyModifiers.HasFlag(KeyModifiers.Shift));

        e.Handled = true;
    }

    /// <summary>
    /// Ends the active viewport drag and releases pointer capture.
    /// </summary>
    private async void OnSceneCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_brushStroke is not null)
        {
            e.Handled = true;
            if (e.Pointer == _brushPointer && !e.GetCurrentPoint(SceneCanvas).Properties.IsLeftButtonPressed)
                await FinishBrushStrokeAsync(e.GetPosition(SceneCanvas));
            return;
        }
        if (_marquee is not null)
        {
            FinishBox(e.GetPosition(SceneCanvas));
            e.Handled = true;
            return;
        }
        if (_isPanning)
        {
            _isPanning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        if (!_dragEntityId.HasValue)
        {
            return;
        }

        FinishTransform(false);
        e.Handled = true;
    }

    /// <summary>
    /// Re-renders scene markers after the viewport receives a new size.
    /// </summary>
    private void OnSceneCanvasSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (_brushStroke is not null) CancelSpritePlacement();
        RenderScene();
    }

    /// <summary>
    /// Zooms around the mouse position so the world point under the cursor remains stationary.
    /// </summary>
    private void OnSceneCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (_brushStroke is not null || _marquee is not null) { e.Handled = true; return; }
        if (_dragEntityId.HasValue) return;
        if (_currentScene is null || SceneCanvas.Bounds.Width <= 0 || SceneCanvas.Bounds.Height <= 0) return;
        var pointer = e.GetPosition(SceneCanvas);
        var center = new Point(SceneCanvas.Bounds.Width / 2, SceneCanvas.Bounds.Height / 2);
        var worldX = (pointer.X - center.X - _cameraOffset.X) / _cameraZoom;
        var worldY = (pointer.Y - center.Y - _cameraOffset.Y) / _cameraZoom;
        double previousZoom = _cameraZoom;
        var nextZoom = Math.Clamp(previousZoom * Math.Pow(1.15, e.Delta.Y), SceneTileMap.Read(_currentScene).Cells.Count>0 ? 0.01 : 0.15, 4.0);
        _cameraZoom = nextZoom;
        _cameraOffset = new Point(
            pointer.X - center.X - worldX * nextZoom,
            pointer.Y - center.Y - worldY * nextZoom);
        if (!TryMovePlainSceneMarkers(singleDrag: false, previousZoom: previousZoom)) RenderScene();
        UpdatePlacementGhost(pointer, _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        UpdatePrefabPlacementGhost(pointer, _snapAlways || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        SetStatus(EditorLocalization.Format("ViewportZoom", _cameraZoom * 100));
        e.Handled = true;
    }

    /// <summary>
    /// Fits all scene entities inside the viewport with a comfortable margin.
    /// </summary>
    private void OnFitViewClick(object? sender, RoutedEventArgs e)
    {
        var tileBounds = SceneTileMap.Read(_currentScene).WorldBounds;
        if (_currentScene is null || (_currentScene.Entities.Length == 0 && tileBounds is null))
        {
            _cameraZoom = 1.0;
            _cameraOffset = new Point(0, 0);
            RenderScene();
            return;
        }

        FitObjects(_currentScene.Entities, tileBounds);
    }

    /// <summary>Frames the specified object origins without changing their world coordinates.</summary>
    private void FitObjects(ForgeSceneEntity[] objects, Rect? tileBounds = null)
    {
        var bounds = objects.Select(entity =>
        {
            var transform = ForgeSceneTransform2D.Read(entity);
            return (X: transform.PositionX, Y: transform.PositionY);
        }).ToArray();
        if (tileBounds is Rect tiles)
            bounds = bounds.Concat([(tiles.X, tiles.Y), (tiles.Right, tiles.Bottom)]).ToArray();
        if (bounds.Length == 0) return;
        var minX = bounds.Min(point => point.X);
        var maxX = bounds.Max(point => point.X);
        var minY = bounds.Min(point => point.Y);
        var maxY = bounds.Max(point => point.Y);
        var spanX = Math.Max(128, maxX - minX + 128);
        var spanY = Math.Max(128, maxY - minY + 128);
        _cameraZoom = Math.Clamp(
            Math.Min((SceneCanvas.Bounds.Width - 64) / spanX, (SceneCanvas.Bounds.Height - 64) / spanY),
            tileBounds is not null ? 0.01 : 0.15, 4.0);
        _cameraOffset = new Point(
            -(minX + maxX) * 0.5 * _cameraZoom,
            -(minY + maxY) * 0.5 * _cameraZoom);
        RenderScene();
        SetStatus(EditorLocalization.Format("ViewportZoom", _cameraZoom * 100));
    }

    /// <summary>
    /// Loads the project's chosen startup scene and switches the UI to the active workspace.
    /// </summary>
    private async Task ShowProjectAsync(ForgeProjectManifest project)
    {
        // Obtain the actual source revision together with the parsed manifest, even for newly created
        // or explicitly saved projects. Do not retain an older caller snapshot and bless newer disk bytes.
        var opened = await _projectService.OpenAsync(project.ProjectFilePath);
        if (opened.ProjectId != project.ProjectId) throw new ForgeWriteConflictException("SaveConflictProject");
        project = opened;
        StartupSceneCatalogReads? startupReads=new(project);
#if FORGE_EDITOR_TEST
        if(ProjectService.PreviousStartupCatalogRowsForSmoke)startupReads=null;
#endif
        var scene = await _projectService.LoadMainSceneAsync(project,startupReads);
        ClearStarterGuide();
        ResetResourceViews();
        StopRuntime();
        SceneCanvas.Children.Clear();
        ClearSpriteCache();
        ClearObjectClipboard();
        _sceneRows = [];
        _currentProject = project;
        ClearPinnedInspector();
        ResetHistory();
        _savedScene = scene;
        _savedSceneRevision = scene.SourceRevision;
        _currentScene = scene;
        _selectedEntityId = null;
        _cameraZoom = 1.0;
        _cameraOffset = new Point(0, 0);
        // Restoring a saved tab must wait for the real scene rows before scanning the catalog.
        _restoringResourceTab = true;
        try { SetProjectOpenState(true); }
        finally { _restoringResourceTab = false; }
        ProjectNameText.Text = project.Name;
        ProjectPathText.Text = project.ProjectFilePath;
        SceneTitleText.Text = EditorLocalization.Format("SceneTitle", scene.Name);
        ProjectFilesList.ItemsSource = BuildProjectFileList();
        RefreshSpriteAssets();
        PrefabNameInput.Text = "";
        RefreshPrefabs();
        NewSceneNameInput.Text = "";
        ProjectStartSceneText.Text = scene.Name + " (" + Path.GetFileName(scene.SceneFilePath) + ")";
        await RefreshSceneListAsync(freshlyLoadedStartup:scene,startupReads:startupReads);
        if (_resourceDock is { } dock) await dock.RefreshAsync();
        ProjectNameInput.Text = project.Name;
        RunPreviewButton.IsEnabled = true;
        SetProjectStartSceneButton.IsEnabled = true;
        RenameSceneButton.IsEnabled = true;
        SceneArchiveButton.IsEnabled = true;
        RefreshHierarchy();
        SetStatus($"Project open: {project.Name}");
    }

    /// <summary>
    /// Refreshes the hierarchy in front-to-back order, retaining the selected object by UUID.
    /// User-entered filters clear an excluded selection; editor actions that select an
    /// excluded object clear the filter instead. Search never changes scene data or history.
    /// </summary>
    private void RefreshHierarchy(Guid? selectedEntityId = null, bool preserveFilter = false, Guid[]? selectionIds = null) =>
        RefreshHierarchyCore(selectedEntityId, preserveFilter, selectionIds, committedTranslation: false);

    /// <summary>Keep every hierarchy/inspector/resource update; an exact translation may reuse only viewport markers.</summary>
    private void RefreshHierarchyCore(Guid? selectedEntityId, bool preserveFilter, Guid[]? selectionIds, bool committedTranslation)
    {
        var all = _currentScene?.Entities ?? [];
        // The hierarchy is explicitly scoped to the open scene, not the project list selection.
        string heading=_currentScene is { } activeScene?EditorLocalization.Format("SceneTitle",activeScene.Name):EditorLocalization.Get("HeadingHierarchy");
        if(!Equals(LeftHierarchySection.Header,heading))LeftHierarchySection.Header=heading;
        var requested = (selectionIds ?? (selectedEntityId is Guid id ? [id] : Array.Empty<Guid>())).ToHashSet();
        var query = SceneHierarchySearch.Text?.Trim() ?? "";
        var matches = HierarchySearch2D.Create(all, query);
        _refreshingHierarchy = true;
        ForgeSceneEntity[] selected;
        try
        {
            if (!preserveFilter && all.Any(e => requested.Contains(e.Id) && !matches(e)))
            {
                SceneHierarchySearch.Text = "";
                query = "";
                matches = HierarchySearch2D.Create(all, query);
            }
            var visible = OrderedHierarchyEntities(all, query, requested).Where(matches).ToArray();
            selected = visible.Where(e => requested.Contains(e.Id)).ToArray();
            SceneHierarchyList.ItemsSource = visible;
            SceneHierarchyList.SelectedItems!.Clear();
            foreach (var entity in selected) SceneHierarchyList.SelectedItems.Add(entity);
            SceneObjectCountText.Text = query.Length == 0
                ? visible.Length == all.Length ? EditorLocalization.Format("ObjectCount", all.Length) :
                    EditorLocalization.Format("HierarchyVisibleCount", visible.Length, all.Length)
                : EditorLocalization.Format("FilteredObjectCount", visible.Length, all.Length);
        }
        finally { _refreshingHierarchy = false; }

        ApplySelectedEntities(selected);
        RefreshPrototypeShapeAvailability();
        QueueHierarchySelectionReveal();
        RefreshFirstProjectGuideContext();
        _resourceDock?.UpdateScene(_currentScene);
        _floatingResourceBrowser?.Browser.UpdateScene(_currentScene);
        if (_currentScene is not null)
            SceneTitleText.Text = EditorLocalization.Format("SceneTitleWithCount", _currentScene.Name, all.Length);
        if (!committedTranslation || !TryMovePlainSceneMarkers(singleDrag: false, committedTranslation: true))
            RenderScene();
    }

    /// <summary>Updates only the editor's visible hierarchy; excluded objects remain in the scene.</summary>
    private void OnHierarchySearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_refreshingHierarchy)
            RefreshHierarchy(preserveFilter: true, selectionIds: SelectedIds());
    }

    /// <summary>Restores the complete hierarchy and focuses the search field.</summary>
    private void OnClearHierarchySearch(object? sender, RoutedEventArgs e)
    {
        SceneHierarchySearch.Text = "";
        SceneHierarchySearch.Focus();
    }

    /// <summary>
    /// Creates a scene object with a staggered initial position and an identity 2D transform.
    /// </summary>
    private ForgeSceneEntity CreateSceneEntity(string name)
    {
        var objectIndex = _currentScene?.Entities.Length ?? 0;
        var transform = new ForgeTransform2D(
            (objectIndex % 4) * 96 - 144,
            (objectIndex / 4) * 72 - 72,
            0,
            1,
            1);

        return ForgeSceneTransform2D.Write(new ForgeSceneEntity
        {
            Id = Guid.NewGuid(),
            Name = name
        }, transform);
    }

    /// <summary>Shows the standard project structure; sprite resources have their own interactive list.</summary>
    private static string[] BuildProjectFileList() =>
        ["Assets/", "  Sprites/", "Scenes/", "Prefabs/", "Scripts/", "Settings/", "Project.forgeproj"];

    private long _spriteCacheRevision;

    /// <summary>Use a bounded, traversal-local miss set only for a dense synchronous hit test.</summary>
    private SceneSpriteFrame? CreateHitTestFrame(int count) =>
        count >= 128 ? new SceneSpriteFrame(_currentProject, _spriteCacheRevision) : null;

    /// <summary>Remember only unresolved exact paths within one synchronous viewport traversal; never retain source bitmaps.</summary>
    private sealed class SceneSpriteFrame(ForgeProjectManifest? project, long revision)
    {
        private const int MissingLimit = 256;
        private HashSet<string>? _missing;

        internal bool IsCurrent(ForgeProjectManifest? current, long version) =>
            ReferenceEquals(project, current) && revision == version;

        // Exact spelling is important on case-sensitive filesystems, even if the existing positive cache is case-insensitive.
        internal bool ContainsMissing(string path) => _missing?.Contains(path) == true;

        internal void RememberMissing(string path)
        {
            _missing ??= new(StringComparer.Ordinal);
            if (_missing.Count < MissingLimit) _missing.Add(path);
        }
    }

    /// <summary>
    /// Loads and caches a project-local sprite bitmap after checking its path and resource limits.
    /// </summary>
    private Bitmap? GetSpriteBitmap(string assetPath) => GetSpriteBitmap(assetPath, null);

    /// <summary>Use the existing caches first; only null path resolution results may be shared in the current viewport frame.</summary>
    private Bitmap? GetSpriteBitmap(string assetPath, SceneSpriteFrame? frame)
    {
        if (_currentProject is null || !ForgeSceneSprite2D.IsValidAssetPath(assetPath))
        {
            return null;
        }

        if (_spriteBitmaps.TryGetValue(assetPath, out var cachedBitmap))
        {
            return cachedBitmap;
        }

        if (_invalidSpriteAssets.Contains(assetPath))
        {
            return null;
        }

        if (frame is not null && frame.IsCurrent(_currentProject, _spriteCacheRevision) && frame.ContainsMissing(assetPath))
            return null;

        try
        {
            var bitmap = LoadSpriteBitmap(assetPath);
            if (bitmap is not null) _spriteBitmaps[assetPath] = bitmap;
            else if (frame is not null && frame.IsCurrent(_currentProject, _spriteCacheRevision))
                frame.RememberMissing(assetPath);
            return bitmap;
        }
        catch (Exception exception)
        {
            _invalidSpriteAssets.Add(assetPath);
            Log($"Could not load sprite '{assetPath}': {exception.Message}");
            return null;
        }
    }

#if FORGE_EDITOR_TEST
    // Actual LoadSpriteBitmap path-resolution attempts, including misses; never present in a release build.
    private long _spriteLoadAttempts;
#endif

    /// <summary>Returns a newly owned, validated bitmap without retaining it in the scene cache.</summary>
    private Bitmap? LoadSpriteBitmap(string assetPath)
    {
        var encoded = ReadSpriteEncoded(assetPath);
        return encoded is null ? null : SpriteImageValidation.DecodeBoundedBitmap(encoded);
    }

    /// <summary>Resolve the current project's direct sprite path and read its bounded exact encoded bytes.</summary>
    private byte[]? ReadSpriteEncoded(string assetPath)
    {
        if (_currentProject is null || !ForgeSceneSprite2D.IsValidAssetPath(assetPath)) return null;
        var projectDirectory = Path.GetDirectoryName(_currentProject.ProjectFilePath);
        if (string.IsNullOrWhiteSpace(projectDirectory)) return null;
#if FORGE_EDITOR_TEST
        _spriteLoadAttempts++;
#endif
        var fullPath = ProjectSpritePath.Resolve(projectDirectory, assetPath);
        if (fullPath is null) return null;
        return SpriteImageValidation.ReadBoundedEncoded(fullPath, 32L * 1024 * 1024);
    }

    /// <summary>
    /// Disposes cached image resources when a project is closed or replaced.
    /// </summary>
    private void ClearSpriteCache()
    {
        _spriteCacheRevision++;
        _spriteTints.Dispose();
        foreach (var bitmap in _spriteBitmaps.Values)
        {
            bitmap.Dispose();
        }

        _spriteBitmaps.Clear();
        _invalidSpriteAssets.Clear();
    }

    /// <summary>
    /// Releases cached sprite bitmaps when the editor window closes.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        ResetResourceViews();
        StopRuntime();
        SceneCanvas.Children.Clear();
        ClearSpriteAssetPreview();
        ClearSpriteCache();
        base.OnClosed(e);
    }

    /// <summary>
    /// Parses all expressions against the same authored transform and enforces safe transform bounds before any edit.
    /// </summary>
    private bool TryReadTransformInputs(ForgeTransform2D current, out ForgeTransform2D transform)
    {
        transform = ForgeTransform2D.Default;
        if (!InspectorNumberExpression.TryEvaluate(TransformXInput.Text, current.PositionX, out var x) ||
            !InspectorNumberExpression.TryEvaluate(TransformYInput.Text, current.PositionY, out var y) ||
            !InspectorNumberExpression.TryEvaluate(TransformRotationInput.Text, current.RotationDegrees, out var rotation) ||
            !InspectorNumberExpression.TryEvaluate(TransformScaleXInput.Text, current.ScaleX, out var scaleX) ||
            !InspectorNumberExpression.TryEvaluate(TransformScaleYInput.Text, current.ScaleY, out var scaleY))
        {
            return false;
        }

        transform = new ForgeTransform2D(x, y, rotation, scaleX, scaleY);
        return IsInspectorTransformValid(transform);
    }

    /// <summary>
    /// Updates the inspector transform fields and their enabled state for the current selection.
    /// </summary>
    private void UpdateTransformInspector(ForgeTransform2D transform)
    {
        TransformXInput.Text = transform.PositionX.ToString("R", CultureInfo.InvariantCulture);
        TransformYInput.Text = transform.PositionY.ToString("R", CultureInfo.InvariantCulture);
        TransformRotationInput.Text = transform.RotationDegrees.ToString("R", CultureInfo.InvariantCulture);
        TransformScaleXInput.Text = transform.ScaleX.ToString("R", CultureInfo.InvariantCulture);
        TransformScaleYInput.Text = transform.ScaleY.ToString("R", CultureInfo.InvariantCulture);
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
        SetSpriteWorldSizeEditable(enabled);
        RefreshInspectorTransformActions(enabled);
    }

    // Marker controls are still rebuilt from current entity, selection and assets; only these fixed colors
    // are immutable shared values, with no mutable brush instance or scene/resource reference retained.
    private static readonly IBrush MarkerNormalFill = new ImmutableSolidColorBrush(0xff416074);
    private static readonly IBrush MarkerSelectedFill = new ImmutableSolidColorBrush(0xff9b4f2c);
    private static readonly IBrush MarkerDisabledFill = new ImmutableSolidColorBrush(0xff484b56);
    private static readonly IBrush MarkerNormalOutline = new ImmutableSolidColorBrush(0xff9ac1cd);
    private static readonly IBrush MarkerSelectedOutline = new ImmutableSolidColorBrush(0xffffab74);
    private static readonly IBrush MarkerDisabledOutline = new ImmutableSolidColorBrush(0xff7c8b99);
    private static readonly IBrush MarkerLockedOutline = new ImmutableSolidColorBrush(0xffb7a1ff);
    private static readonly IBrush MarkerLabel = new ImmutableSolidColorBrush(0xffffffff);

    // Only the validated initial path/region, never a library, scene, bitmap or mutable frame array.
    private readonly record struct SceneMarkerSprite(string? Path, TileSourceRect? Region);
    private readonly record struct MarkerAnimationKey(int Version, System.Text.Json.JsonElement Clips, Guid Default, Guid? Moving);
    private sealed record MarkerAnimationEntry(MarkerAnimationKey Key, SceneMarkerSprite Sprite);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ForgeSceneComponent, MarkerAnimationEntry> _markerAnimations = new();

    /// <summary>Recognize the exact immutable JSON payload and validated scalar identities of a named library.</summary>
    private static bool TryMarkerAnimationKey(ForgeSceneComponent component, out MarkerAnimationKey key)
    {
        key = default;
        if (component.SchemaVersion is not (4 or 5 or 6 or 7 or 8 or 9)) return false;
        var data = component.Data;
        bool hasMoving = component.SchemaVersion == 5 || (component.SchemaVersion >= 6 && data.ContainsKey("moving_clip_id"));
        if (data.Count != (hasMoving ? 3 : 2) ||
            !data.TryGetValue("clips", out var rawClips) ||
            rawClips is not System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.Array } clips ||
            !data.TryGetValue("default_clip_id", out var rawDefault) || ReadId(rawDefault) is not Guid defaultId)
            return false;
        Guid? moving = null;
        if (hasMoving && (!data.TryGetValue("moving_clip_id", out var rawMoving) ||
            (moving = ReadId(rawMoving)) is null)) return false;
        key = new(component.SchemaVersion, clips, defaultId, moving);
        return true;

        static Guid? ReadId(object? raw)
        {
            var id = raw switch
            {
                Guid value => value,
                System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.String } element
                    when element.TryGetGuid(out var value) => value,
                _ => Guid.Empty
            };
            return id == Guid.Empty ? null : id;
        }
    }

#if FORGE_EDITOR_TEST
    private bool _previousAnimatedMarkerHitRead;
#endif

    /// <summary>Dense hit traversal may consume the same exact validated named-animation projection as scene drawing.
    /// Static, mutable legacy, malformed-key and small-scene paths retain their original reads.</summary>
    private SceneMarkerSprite? HitMarkerSprite(ForgeSceneEntity entity,SceneSpriteFrame? frame)
    {
#if FORGE_EDITOR_TEST
        if(_previousAnimatedMarkerHitRead)return null;
#endif
        if(frame is null||!frame.IsCurrent(_currentProject,_spriteCacheRevision))return null;
        var component=entity.Components.FirstOrDefault(item=>item.TypeId==SceneSpriteAnimation.TypeId);
        return component is not null&&TryMarkerAnimationKey(component,out _)?ReadMarkerSprite(entity):null;
    }

    /// <summary>Reuse only the initial frame of an unchanged, fully validated named animation payload.</summary>
    private SceneMarkerSprite ReadMarkerSprite(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(item => item.TypeId == SceneSpriteAnimation.TypeId);
        if (component is null)
            return new(ForgeSceneSprite2D.ReadAssetPath(entity), SceneSpriteRegion.Read(entity));

        // Legacy authoring may contain mutable CLR arrays; keep its existing strict read path.
        bool cacheable = TryMarkerAnimationKey(component, out var key);
        if (_markerAnimations.TryGetValue(component, out var cached))
        {
            if (cacheable && cached.Key == key) return cached.Sprite;
            // Do not retain the old JSON document after a replacement, even if the new payload is invalid.
            _markerAnimations.Remove(component);
        }

        // A missing/malformed/new key must always follow the original full validation.
        var clip = SceneSpriteAnimation.Read(entity)!;
        var sprite = new SceneMarkerSprite(clip.Initial, clip.InitialRegion);
        if (cacheable) _markerAnimations.Add(component, new(key, sprite));
        return sprite;
    }

    /// <summary>
    /// Creates either the imported sprite image or a labeled placeholder for a scene object.
    /// </summary>
    private Control CreateSceneMarkerContent(ForgeSceneEntity entity, SceneSpriteFrame? frame = null, SceneMarkerSprite? sprite = null)
    {
        var assetPath = sprite.HasValue ? sprite.Value.Path : SceneSpriteAnimation.EditorSprite(entity);
        var bitmap = assetPath is null ? null : GetSpriteBitmap(assetPath, frame);
        var region = sprite.HasValue ? sprite.Value.Region : SceneSpriteRegion.Displayed(entity);
        if (bitmap is not null&&SceneSpriteRegion.Pixels(bitmap,region).HasValue)
        {
            var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
            var tinted = _spriteTints.Get(bitmap, appearance.TintRgb);
            if (tinted is null)
                return new TextBlock { Text = EditorLocalization.Get("SpriteTintUnavailable"), TextWrapping = TextWrapping.Wrap,
                    Foreground = Brushes.Gold, TextAlignment = TextAlignment.Center, IsHitTestVisible = false };
            var image = new Image
            {
                Source = SceneSpriteRegion.Image(tinted,region),
                // Preserve the explicitly authored nonuniform scale, not the original aspect twice.
                Stretch = Stretch.Fill,
                Opacity = appearance.Opacity,
                RenderTransform = appearance.ImageMirror(),
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                Margin = new Thickness(2),
                IsHitTestVisible = false
            };
            appearance.ApplyBlend(image);
            return image;
        }

        return new TextBlock
        {
            Text = assetPath is null ? entity.Name : $"{entity.Name}\nMissing sprite",
            FontSize = 10,
            Foreground = assetPath is null ? MarkerLabel : MarkerSelectedOutline,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            Margin = new Thickness(3),
            IsHitTestVisible = false
        };
    }

    /// <summary>Collect only plain labels from the current canvas; never retain an image or another scene.</summary>
    private Dictionary<Guid, Border>? PreviousPlainMarkers()
    {
        if (SceneCanvas.Children.Count < 128) return null;
        Dictionary<Guid, Border>? previous = null;
        foreach (var visual in SceneCanvas.Children)
            if (visual is Border { Tag: Guid id, Child: TextBlock label } marker &&
                ReferenceEquals(label.Foreground, MarkerLabel))
                (previous ??= new()).TryAdd(id, marker);
        return previous;
    }

    /// <summary>Reuse a detached plain marker only when all authored and editor presentation fields still match.</summary>
    private static bool PlainMarkerMatches(Border marker, ForgeSceneEntity entity, double width, double height,
        double rotation, IBrush fill, IBrush outline, double opacity) =>
        marker.Child is TextBlock label && label.Text == entity.Name && ReferenceEquals(label.Foreground, MarkerLabel) &&
        MarkerShellMatches(marker, width, height, rotation, fill, outline, opacity);

    /// <summary>Check the common border geometry and editor-owned colors independently of its content.</summary>
    private static bool MarkerShellMatches(Border marker, double width, double height, double rotation,
        IBrush fill, IBrush outline, double opacity) =>
        marker.Width == width && marker.Height == height && marker.Opacity == opacity &&
        ReferenceEquals(marker.Background, fill) && ReferenceEquals(marker.BorderBrush, outline) &&
        marker.RenderTransform is RotateTransform transform && transform.Angle == rotation;

    /// <summary>Move only an already matching large viewport of plain labels or default whole-image sprites during pan or group translation.</summary>
    private bool TryPanPlainScene() => TryMovePlainSceneMarkers(singleDrag: false,
        selectedPan: _isPanning && !_dragEntityId.HasValue && _selectedEntityId.HasValue);

    /// <summary>Also allow single transform, selected pan or wheel zoom, with matching markers and owned handles.</summary>
    private bool TryMovePlainSceneMarkers(bool singleDrag, bool selectedPan = false, double? previousZoom = null,
        ForgeTransform2D? previousTransform = null, bool committedTranslation = false)
    {
        bool zooming = previousZoom.HasValue;
        bool reshaping = previousTransform.HasValue;
        if (reshaping && (!singleDrag || zooming || selectedPan || _tool == DragTool.Move)) return false;
        bool selectedMotion = singleDrag || selectedPan || ((zooming || committedTranslation) && _selectedEntityId.HasValue);
        if (committedTranslation && (singleDrag || selectedPan || zooming || reshaping ||
            _isPanning || _dragEntityId.HasValue || _marquee is not null || _placementAsset is not null))
            return false;
        // A wheel with any ongoing manipulation or placement ghost keeps the full-render path.
        if (zooming && (_isPanning || _dragEntityId.HasValue || _placementAsset is not null ||
            !double.IsFinite(previousZoom!.Value) || previousZoom.Value <= 0))
            return false;
        if (_currentScene is not { } scene || (!selectedMotion && _selectedEntityId.HasValue) ||
            SceneCanvas.Children.Count < 128 || SceneCanvas.Bounds.Width <= 0 || SceneCanvas.Bounds.Height <= 0 || SceneDepthSort.Read(scene))
            return false;
        int handles = selectedMotion ? 2 : 0;
        if (selectedMotion)
        {
            if (_selectedEntityId is not Guid activeId ||
                (singleDrag && (_dragEntityId != activeId || (_tool != DragTool.Move && !reshaping))) ||
                (selectedPan && (!_isPanning || _dragEntityId.HasValue)) ||
                !CanPick(activeId) || SceneCanvas.Children.Count - handles < 128 ||
                SceneCanvas.Children[^2] is not Border { Tag: TransformHandleKind.Rotation } ||
                SceneCanvas.Children[^1] is not Border { Tag: TransformHandleKind.Scale })
                return false;
        }
        var tiles = SceneTileMap.Read(scene);
        if (tiles.HasBackground || tiles.HasForeground) return false;

        // Only simple transform/default whole-image sprites are eligible. No crop, animation,
        // presentation/tint, collider, joint, material or custom overlay is skipped.
        // Validate every current entity/marker in the existing manual painter order first.
        // A failed check must not move any existing control before the ordinary rebuild.
        var positions = new Point[SceneCanvas.Children.Count - handles];
        // Non-zoom motion keeps its existing compact position-only scratch.
        var sizes = zooming ? new Size[positions.Length] : null;
        ForgeSceneEntity? active = null;
        int activeIndex = -1;
        Size activeSize = default;
        ForgeTransform2D activeTransform = default;
        int index = 0;
        foreach (var entity in scene.Entities)
        {
            bool hasTransform = false, hasSprite = false;
            foreach (var component in entity.Components)
            {
                if (component.TypeId == "forge.transform2d" && !hasTransform) hasTransform = true;
                else if (component.TypeId == "forge.sprite2d" && !hasSprite) hasSprite = true;
                else return false;
            }
            if (_hiddenObjects.Contains(entity.Id)) continue;
            if (index >= positions.Length || SceneCanvas.Children[index] is not Border { Tag: Guid id } marker || id != entity.Id)
                return false;
            bool isActive = selectedMotion && entity.Id == _selectedEntityId;
            if (isActive) active = entity;
            var transform = ForgeSceneTransform2D.Read(entity);
            // Only the active rotate/scale marker may have different old geometry.
            var oldTransform = isActive && previousTransform.HasValue ? previousTransform.Value : transform;
            bool resizeMarker = zooming || isActive && reshaping;
            var path = hasSprite ? ForgeSceneSprite2D.ReadAssetPath(entity) : null;
            var selected = IsSelected(entity.Id);
            var (fill, outline, opacity) = MarkerColors(entity, selected);
            Size size;
            if (hasSprite)
            {
                // A missing/unresolved or changed bitmap must use the ordinary loader next frame.
                // No image or path is retained here; compare the actual live source against the
                // current project's existing positive cache, preserving explicit resource refresh.
                if (_currentProject is null || path is null || !ForgeSceneSprite2D.IsValidAssetPath(path) ||
                    !_spriteBitmaps.TryGetValue(path, out var bitmap) || marker.Child is not Image image ||
                    !ReferenceEquals(image.Source, bitmap) || image.Opacity != 1 || image.RenderTransform is not null ||
                    image.Stretch != Stretch.Fill || image.Margin != new Thickness(2) ||
                    image.IsHitTestVisible || RenderOptions.GetBitmapBlendingMode(image) == BitmapBlendingMode.Plus)
                    return false;
                size = MarkerSize(entity, oldTransform, sprite: new SceneMarkerSprite(path, null), zoom: previousZoom);
                if (!MarkerShellMatches(marker, size.Width, size.Height, oldTransform.RotationDegrees, fill, outline, opacity))
                    return false;
                if (resizeMarker) size = MarkerSize(entity, transform, sprite: new SceneMarkerSprite(path, null));
            }
            else
            {
                size = MarkerSize(entity, oldTransform, sprite: new SceneMarkerSprite(null, null), zoom: previousZoom);
                if (!PlainMarkerMatches(marker, entity, size.Width, size.Height, oldTransform.RotationDegrees, fill, outline, opacity))
                    return false;
                if (resizeMarker) size = MarkerSize(entity, transform, sprite: new SceneMarkerSprite(null, null));
            }
            if (sizes is not null) sizes[index] = size;
            if (isActive && reshaping)
            {
                activeIndex = index;
                activeSize = size;
                activeTransform = transform;
            }
            positions[index++] = new Point(
                SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + transform.PositionX * _cameraZoom - size.Width / 2,
                SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + transform.PositionY * _cameraZoom - size.Height / 2);
        }
        // Extra controls include ghosts, brushes, marquee or other overlays; use the normal path.
        if (index != positions.Length || selectedMotion && active is null) return false;

        RefreshPinnedInspector();
        _spriteTints.BeginFrame();
        RenderSceneGrid();
        DrawCameraGuide();
        SceneEmptyText.IsVisible = false;
        for (int i = 0; i < positions.Length; i++)
        {
            var marker = SceneCanvas.Children[i];
            if (sizes is not null)
            {
                marker.Width = sizes[i].Width;
                marker.Height = sizes[i].Height;
            }
            else if (i == activeIndex)
            {
                marker.Width = activeSize.Width;
                marker.Height = activeSize.Height;
                marker.RenderTransform = new RotateTransform(activeTransform.RotationDegrees);
            }
            Canvas.SetLeft(marker, positions[i].X);
            Canvas.SetTop(marker, positions[i].Y);
        }
        if (active is not null)
        {
            // Only the two owned trailing handles are replaced, using their original rendering path.
            SceneCanvas.Children.RemoveAt(positions.Length + 1);
            SceneCanvas.Children.RemoveAt(positions.Length);
            // Preserve the ordinary selected guide evaluation even during a camera pan.
            // Eligible simple entities have no route/light/shadow component; more complex
            // scenes have already taken the unchanged full-render fallback.
            DrawTileRouteGuide(active, tiles);
            DrawLightGuide(active);
            DrawShadowGuide(active);
            DrawTriggerZoneGuide(active);
            DrawHandles(active);
        }
        return true;
    }

#if FORGE_EDITOR_TEST
    private int _hierarchySelectionMarkerReuseCount;
#endif

    /// <summary>For selection-only hierarchy events, retain strictly verified dense plain/default-sprite markers;
    /// all other viewport states use the complete ordinary render.</summary>
    private bool TryRefreshHierarchySelectionMarkers(Guid? previousSingle, Guid[] previousGroup)
    {
#if FORGE_EDITOR_TEST
        if (Environment.GetEnvironmentVariable("FORGE_DISABLE_HIERARCHY_SELECTION_MARKER_REUSE") == "1") return false;
#endif
        if (_currentScene is not { } scene || _currentProject is null ||
            SceneCanvas.Bounds.Width <= 0 || SceneCanvas.Bounds.Height <= 0 ||
            SceneCanvas.Children.Count < 128 || SceneDepthSort.Read(scene) ||
            _runtimeService is not null || _dragEntityId.HasValue || _isPanning || _marquee is not null ||
            _placementAsset is not null || _prefabPlacement is not null || _brushStroke is not null || _eraseOperation is not null)
            return false;
        var tiles = SceneTileMap.Read(scene);
        if (tiles.HasBackground || tiles.HasForeground) return false;

        bool oldActive = previousSingle is Guid oldId && CanPick(oldId) && scene.Entities.Any(e => e.Id == oldId);
        int count = SceneCanvas.Children.Count - (oldActive ? 2 : 0);
        if (count < 128 || oldActive &&
            (SceneCanvas.Children[^2] is not Border { Tag: TransformHandleKind.Rotation } ||
             SceneCanvas.Children[^1] is not Border { Tag: TransformHandleKind.Scale })) return false;

        var oldMembership = previousGroup.Length >= GroupMembershipThreshold ? previousGroup.ToHashSet() : null;
        bool WasSelected(Guid id) => previousSingle == id || (oldMembership?.Contains(id) ?? previousGroup.Contains(id));
        int index = 0;
        ForgeSceneEntity? active = null;
        foreach (var entity in scene.Entities)
        {
            bool hasTransform = false, hasSprite = false;
            foreach (var component in entity.Components)
            {
                if (component.TypeId == "forge.transform2d" && !hasTransform) hasTransform = true;
                else if (component.TypeId == "forge.sprite2d" && !hasSprite) hasSprite = true;
                else return false;
            }
            if (entity.Id == _selectedEntityId) active = entity;
            if (_hiddenObjects.Contains(entity.Id)) continue;
            if (index >= count || SceneCanvas.Children[index] is not Border { Tag: Guid id } marker ||
                id != entity.Id || !ReferenceEquals(marker.Parent, SceneCanvas) ||
                marker.BorderThickness != new Thickness(2) || marker.CornerRadius != new CornerRadius(5) ||
                marker.RenderTransformOrigin != new RelativePoint(0.5, 0.5, RelativeUnit.Relative)) return false;
            var transform = ForgeSceneTransform2D.Read(entity);
            var (fill, outline, opacity) = MarkerColors(entity, WasSelected(id));
            Size size;
            if (hasSprite)
            {
                var path = ForgeSceneSprite2D.ReadAssetPath(entity);
                if (path is null || !ForgeSceneSprite2D.IsValidAssetPath(path) ||
                    !_spriteBitmaps.TryGetValue(path, out var bitmap) || marker.Child is not Image image ||
                    !ReferenceEquals(image.Source, bitmap) || image.Opacity != 1 || image.RenderTransform is not null ||
                    image.Stretch != Stretch.Fill || image.Margin != new Thickness(2) || image.IsHitTestVisible ||
                    RenderOptions.GetBitmapBlendingMode(image) == BitmapBlendingMode.Plus)
                    return false;
                size = MarkerSize(entity, transform, sprite: new SceneMarkerSprite(path, null));
                if (!MarkerShellMatches(marker, size.Width, size.Height, transform.RotationDegrees, fill, outline, opacity))
                    return false;
            }
            else
            {
                size = MarkerSize(entity, transform, sprite: new SceneMarkerSprite(null, null));
                if (!PlainMarkerMatches(marker, entity, size.Width, size.Height, transform.RotationDegrees, fill, outline, opacity))
                    return false;
            }
            if (Canvas.GetLeft(marker) != SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + transform.PositionX * _cameraZoom - size.Width / 2 ||
                Canvas.GetTop(marker) != SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + transform.PositionY * _cameraZoom - size.Height / 2)
                return false;
            index++;
        }
        // Every marker and trailing overlay was checked before touching any existing visual.
        if (index != count) return false;
        RefreshPinnedInspector();
        _spriteTints.BeginFrame();
        RenderSceneGrid();
        DrawCameraGuide();
        SceneEmptyText.IsVisible = false;
        index = 0;
        foreach (var entity in scene.Entities)
        {
            if (_hiddenObjects.Contains(entity.Id)) continue;
            var marker = (Border)SceneCanvas.Children[index++];
            var (fill, outline, opacity) = MarkerColors(entity, IsSelected(entity.Id));
            if (!ReferenceEquals(marker.Background, fill)) marker.Background = fill;
            if (!ReferenceEquals(marker.BorderBrush, outline)) marker.BorderBrush = outline;
            if (marker.Opacity != opacity) marker.Opacity = opacity;
        }
        if (oldActive)
        {
            SceneCanvas.Children.RemoveAt(count + 1);
            SceneCanvas.Children.RemoveAt(count);
        }
        if (active is not null)
        {
            DrawTileRouteGuide(active, tiles);
            if (CanPick(active.Id))
            {
                DrawLightGuide(active);
                DrawShadowGuide(active);
                DrawTriggerZoneGuide(active);
                DrawHandles(active);
            }
        }
#if FORGE_EDITOR_TEST
        _hierarchySelectionMarkerReuseCount++;
#endif
        return true;
    }

    /// <summary>Share the exact editor state colors between an ordinary marker and the plain pan guard.</summary>
    private (IBrush Fill, IBrush Outline, double Opacity) MarkerColors(ForgeSceneEntity entity, bool selected) =>
        (!entity.Enabled ? MarkerDisabledFill : selected ? MarkerSelectedFill : MarkerNormalFill,
         _fixedObjects.Contains(entity.Id) ? MarkerLockedOutline : !entity.Enabled ? MarkerDisabledOutline :
            selected ? MarkerSelectedOutline : MarkerNormalOutline,
         entity.Enabled ? 1.0 : 0.55);

    /// <summary>
    /// Draws scene objects as transformable markers around the viewport origin.
    /// </summary>
    private void RenderScene()
    {
        RefreshPinnedInspector();
        // These frame-local candidates are detached below, then reattached in the same painter order.
        var previousPlain = PreviousPlainMarkers();
        SceneCanvas.Children.Clear();
        _spriteTints.BeginFrame();
        RenderSceneGrid();
        DrawCameraGuide();
        var entities = _currentScene?.Entities ?? [];
        var tiles=SceneTileMap.Read(_currentScene);
        SceneEmptyText.IsVisible = entities.Length == 0 && tiles.Cells.Count == 0;
        if (_currentScene is null || SceneCanvas.Bounds.Width <= 0 || SceneCanvas.Bounds.Height <= 0)
        {
            return;
        }

        if (tiles.HasBackground)
            SceneCanvas.Children.Add(new TileMapCanvas(tiles, new Point(-_cameraOffset.X/_cameraZoom,-_cameraOffset.Y/_cameraZoom), _cameraZoom, GetSpriteBitmap)
                { Width=SceneCanvas.Bounds.Width, Height=SceneCanvas.Bounds.Height, IsHitTestVisible=false });

        // The frame is passed only to synchronous marker/handle lookup. Deferred TileMapCanvas and
        // all external resource, hit-test and import lookups keep the original method and retry independently.
        var spriteFrame = new SceneSpriteFrame(_currentProject, _spriteCacheRevision);
        foreach (var entity in SceneSpritePresentation.DrawOrder(entities, SceneDepthSort.Read(_currentScene)))
        {
            if (_hiddenObjects.Contains(entity.Id)) continue;
            var transform = ForgeSceneTransform2D.Read(entity);
            var sprite = ReadMarkerSprite(entity);
            var size = MarkerSize(entity, transform, spriteFrame, sprite);
            var markerWidth = size.Width;
            var markerHeight = size.Height;
            var selected = IsSelected(entity.Id);
            var (fill, outline, opacity) = MarkerColors(entity, selected);
            Border marker;
            // Do not share visual instances with a new sprite, material, missing texture, renamed
            // object, or changed geometry/style. The ordinary creation and validation path stays intact.
            if (sprite.Path is null && previousPlain is not null && previousPlain.Remove(entity.Id, out var previous) &&
                PlainMarkerMatches(previous, entity, markerWidth, markerHeight, transform.RotationDegrees, fill, outline, opacity) &&
                SceneMaterials.Read(entity) is null)
                marker = previous;
            else
            {
                marker = new Border
                {
                    Width = markerWidth,
                    Height = markerHeight,
                    Background = fill,
                    BorderBrush = outline,
                    Opacity = opacity,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(5),
                    RenderTransform = new RotateTransform(transform.RotationDegrees),
                    RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                    Tag = entity.Id,
                    Child = CreateSceneMarkerContent(entity, spriteFrame, sprite)
                };

                if (SceneMaterials.Read(entity).HasValue && marker.Child is not Image)
                {
                    var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
                    marker.Background = new SolidColorBrush(Color.FromRgb((byte)(appearance.TintRgb >> 16),
                        (byte)(appearance.TintRgb >> 8), (byte)appearance.TintRgb));
                    marker.Opacity = entity.Enabled ? appearance.Opacity : appearance.Opacity * .55;
                }

                // Additive images must blend with the scene, not an opaque editor selection fill.
                if (marker.Child is Image && SceneSpritePresentation.Read(entity)?.IsAdditive == true)
                    marker.Background = Brushes.Transparent;
            }
            Canvas.SetLeft(marker, SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + transform.PositionX * _cameraZoom - markerWidth / 2);
            Canvas.SetTop(marker, SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + transform.PositionY * _cameraZoom - markerHeight / 2);
            SceneCanvas.Children.Add(marker);
            DrawCollider(entity, transform, selected);
            // A standalone invisible trigger remains discoverable on the scene without covering other objects' hit tests.
            if(entity.Id!=_selectedEntityId&&ForgeSceneSprite2D.ReadAssetPath(entity) is null&&SceneBox2D.Read(entity) is null&&
                SceneTriggerZone2D.Read(entity).HasValue)DrawTriggerZoneGuide(entity,active:false);
        }
        if (tiles.HasForeground && TileForegroundToggle.IsChecked==true)
            SceneCanvas.Children.Add(new TileMapCanvas(tiles,new Point(-_cameraOffset.X/_cameraZoom,-_cameraOffset.Y/_cameraZoom),_cameraZoom,GetSpriteBitmap,true)
                {Width=SceneCanvas.Bounds.Width,Height=SceneCanvas.Bounds.Height,Opacity=.65,IsHitTestVisible=false});
        DrawDistanceJoints(entities);
        var active = entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if(active is not null)DrawTileRouteGuide(active,tiles);
        if (active is not null && CanPick(active.Id))
        {
            DrawLightGuide(active);
            DrawShadowGuide(active);
            DrawTriggerZoneGuide(active);
            DrawHandles(active, spriteFrame);
        }
    }

    /// <summary>Switch editor-only foreground visibility without modifying scene or runtime.</summary>
    private void OnTileForegroundToggle(object? sender, RoutedEventArgs args) => RenderScene();

    // Grid lines belong to their own non-hit-testable canvas; their geometry depends only on these viewport settings.
    private readonly record struct SceneGridPresentation(double Width, double Height, bool Visible, int Step, double Zoom, Point Offset);
    private SceneGridPresentation? _renderedSceneGrid;

    /// <summary>
    /// Draws a camera-aware world grid with stronger origin axes and adaptive spacing.
    /// Reuse unchanged lines across hierarchy search, selection and other scene redraws.
    /// </summary>
    private void RenderSceneGrid()
    {
        var width = SceneGridCanvas.Bounds.Width;
        var height = SceneGridCanvas.Bounds.Height;
        var presentation = new SceneGridPresentation(width, height, _showGrid, _gridStep, _cameraZoom, _cameraOffset);
        if (_renderedSceneGrid == presentation) return;
        if (_renderedSceneGrid?.Zoom != _cameraZoom)
            StudioZoom.Content=(_cameraZoom*100).ToString("0.#",CultureInfo.CurrentCulture)+"%";
        // A pan changes only endpoints and occasionally axis style/count. Keep the existing,
        // exclusively grid-owned lines attached; size, zoom, spacing and visibility changes
        // still rebuild through the normal path.
        var reuse = _renderedSceneGrid is { } previous &&
            (previous with { Offset = presentation.Offset }) == presentation;
        _renderedSceneGrid = null; // publish a cache key only after updating the actual canvas successfully
        if (!reuse || width <= 0 || height <= 0 || !_showGrid)
            SceneGridCanvas.Children.Clear();
        if (width <= 0 || height <= 0 || !_showGrid)
        {
            _renderedSceneGrid = presentation;
            return;
        }
        var spacing = _gridStep * _cameraZoom;
        while (spacing < 12) spacing *= 2;
        var originX = width / 2 + _cameraOffset.X;
        var originY = height / 2 + _cameraOffset.Y;
        var firstX = originX - Math.Ceiling(originX / spacing) * spacing;
        var firstY = originY - Math.Ceiling(originY / spacing) * spacing;
        int lineIndex = 0;

        for (var x = firstX; x <= width; x += spacing)
        {
            if (x < 0) continue;
            PutGridLine(lineIndex++, new Point(x, 0), new Point(x, height), Math.Abs(x - originX) < 0.5);
        }
        for (var y = firstY; y <= height; y += spacing)
        {
            if (y < 0) continue;
            PutGridLine(lineIndex++, new Point(0, y), new Point(width, y), Math.Abs(y - originY) < 0.5);
        }
        while (SceneGridCanvas.Children.Count > lineIndex)
            SceneGridCanvas.Children.RemoveAt(SceneGridCanvas.Children.Count - 1);
        _renderedSceneGrid = presentation;
    }

    private static readonly IBrush GridMinorStroke = new ImmutableSolidColorBrush(0xff303543);
    private static readonly IBrush GridAxisStroke = new ImmutableSolidColorBrush(0xff586172);

    /// <summary>Update a grid-owned line in painter order or append a new line when it is needed.</summary>
    private void PutGridLine(int index, Point start, Point end, bool axis)
    {
        var line = index < SceneGridCanvas.Children.Count
            ? (Avalonia.Controls.Shapes.Line)SceneGridCanvas.Children[index]
            : new Avalonia.Controls.Shapes.Line();
        line.StartPoint = start;
        line.EndPoint = end;
        line.Stroke = axis ? GridAxisStroke : GridMinorStroke;
        line.StrokeThickness = axis ? 1.5 : 1;
        if (index == SceneGridCanvas.Children.Count) SceneGridCanvas.Children.Add(line);
    }

    /// <summary>
    /// Handles common editor shortcuts without intercepting text editing keystrokes.
    /// </summary>
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && WelcomePanel.IsVisible && RecentFilterBar.IsVisible && e.Key==Key.F && e.KeyModifiers==KeyModifiers.Control)
        { RecentFilter.Focus(); RecentFilter.SelectAll(); e.Handled=true; return; }
        if (_hierarchyDrag is not null)
        {
            if (e.Key == Key.Escape) CancelHierarchyDrag();
            e.Handled = true;
            return;
        }
        if (_marquee is not null)
        {
            if (e.Key == Key.Escape) FinishBox(null);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && _prefabPlacement is not null)
        {
            CancelPrefabPlacement();
            SetStatus(EditorLocalization.Get("PrefabPlacementCancelled"));
            e.Handled = true;
            return;
        }
        if (SceneCanvas.IsFocused && (e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift) &&
            NudgeSelection(e.Key, e.KeyModifiers == KeyModifiers.Shift))
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && (_placementAsset is not null || _spritePickerMode))
        {
            CancelSpritePlacement();
            SetStatus(EditorLocalization.Get("SpritePlacementCancelled"));
            e.Handled = true;
            return;
        }
        if (_dragEntityId.HasValue)
        {
            if (e.Key == Key.Escape) FinishTransform(true);
            e.Handled = true;
            return;
        }
        if (HandleSceneObjectFinderShortcut(e) || HandleWorkspaceShortcut(e))
        {
            e.Handled = true;
            return;
        }
        var control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (control && e.Key == Key.S)
        {
            OnSaveProjectClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (control && e.Key == Key.O)
        {
            OnOpenProjectClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (control && e.Key == Key.N)
        {
            OnNewProjectClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Source is TextBox || _resourceDock is { IsKeyboardFocusWithin: true }) return;
        if (_currentScene is not null && !_dragEntityId.HasValue && HandleEditShortcut(e))
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F5 && e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _runtimeService is not null)
        {
            OnStopClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F5 && !e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _runtimeService is null && _currentProject is not null)
        {
            OnRunClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F7 && _runtimeService is not null)
        {
            OnPauseRuntimeClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F6 && _runtimePaused)
        {
            OnStepRuntimeClick(this, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && SelectedIds().Length != 0)
        {
            OnDeleteObjectClick(this, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && SelectedIds().Length != 0)
        {
            RefreshHierarchy();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Appends a timestamped message to the output panel.
    /// </summary>
    private void Log(string message)
    {
        OutputTextBox.Text += $"[{DateTime.Now:HH:mm:ss}] {EditorLocalization.Translate(message)}{Environment.NewLine}";
    }

    private string? _welcomeNameErrorInput;

    /// <summary>Only a genuinely changed input dismisses the name error. Avalonia may deliver the
    /// TextChanged event after a rapid Create click has already reported an error for that same input.</summary>
    private void OnLauncherNameChanged(object? sender, TextChangedEventArgs args)
    {
        if (!WelcomePanel.IsVisible) return;
        string current = ProjectNameInput.Text ?? "";
        if (_welcomeNameErrorInput is { } attempted)
        {
            if (!string.Equals(current, attempted, StringComparison.Ordinal)) ClearWelcomeStatus();
        }
        else if (!string.IsNullOrWhiteSpace(current)) ClearWelcomeStatus();
    }

    /// <summary>Dismiss a launcher notice when the user changes input, starts a new operation or leaves the launcher.</summary>
    private void ClearWelcomeStatus()
    {
        _welcomeNameErrorInput = null;
        WelcomeStatusArea.IsVisible = false;
        WelcomeStatusText.Text = "";
    }

    /// <summary>Route status to the visible surface: editor status bar or launcher message area.</summary>
    private void SetStatus(string message, bool warning = false)
    {
        string localized = EditorLocalization.Translate(message);
        StatusText.Text = localized;
        if (!WelcomePanel.IsVisible) return;
        WelcomeStatusText.Text = localized;
        WelcomeStatusText.Foreground = warning ? Brushes.Gold : Brushes.LightGray;
        WelcomeStatusArea.IsVisible = !string.IsNullOrWhiteSpace(localized);
    }

    /// <summary>Give a novice-friendly, path-free explanation for known start-screen project failures only.</summary>
    private static string? LauncherProjectErrorKey(Exception error) => error switch
    {
        System.Text.Json.JsonException => "LauncherProjectBadJson",
        InvalidDataException => "LauncherProjectInvalidData",
        FileNotFoundException => "LauncherProjectMissingFile",
        UnauthorizedAccessException => "LauncherProjectNoAccess",
        _ => null
    };

    /// <summary>Keep full diagnostics in the existing editor log/status; simplify only the visible launcher notice.</summary>
    private void ReportLauncherProjectError(string operation, Exception error)
    {
        ReportError(operation, error);
        if (WelcomePanel.IsVisible && LauncherProjectErrorKey(error) is { } key)
            WelcomeStatusText.Text = $"{EditorLocalization.Translate(operation)}. {EditorLocalization.Get(key)}";
    }

    /// <summary>
    /// Displays an operation failure in the status bar and output panel.
    /// </summary>
    private void ReportError(string operation, Exception exception)
    {
        Console.Error.WriteLine($"{operation}: {exception}");
        SetStatus($"{EditorLocalization.Translate(operation)}: {exception.Message}", warning: true);
        Log($"ERROR — {EditorLocalization.Translate(operation)}: {exception.Message}");
    }
}
