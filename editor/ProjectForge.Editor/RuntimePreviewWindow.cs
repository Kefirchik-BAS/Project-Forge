using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace ProjectForge.Editor;

/// <summary>
/// Presents the native ECS World state in a separate runtime preview window using the editor's 2D surface.
/// </summary>
internal sealed partial class RuntimePreviewWindow : Window
{
    private readonly string _projectDirectory;
    private EngineRuntimeService _runtimeService;
    private readonly Canvas _canvas;
    private readonly TextBlock _headerText;
    private readonly TextBlock _movementHint = new()
    {
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Thickness(10, 4),
        TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, FontSize = 13
    };
    private readonly TextBlock _logicText = new()
    {
        Margin = new Thickness(10, 4), FontSize = 15, Foreground = Brushes.White,
        TextWrapping = TextWrapping.Wrap, IsVisible = false
    };
    private readonly TextBlock _gameStatus = new() { Margin = new Thickness(10, 4), FontSize = 16, Foreground = Brushes.Gold, IsVisible = false };
    private readonly TextBlock _userBehaviourStatus = new()
    {
        Name = "UserBehaviourStatus", Margin = new Thickness(10, 4), FontSize = 13,
        Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap, IsVisible = false
    };
    private readonly ProgressBar _healthMeter = new()
    {
        Minimum = 0, Maximum = 100, Width = 160, Height = 8, Margin = new Thickness(10, 4),
        Foreground = new SolidColorBrush(Color.Parse("#70D59D")), IsVisible = false
    };
    private readonly ProgressBar _goalMeter = new()
    {
        Minimum = 0, Maximum = 1, Width = 120, Height = 8, Margin = new Thickness(10, 4),
        Foreground = new SolidColorBrush(Color.Parse("#FFD36B")), IsVisible = false
    };
    private readonly WrapPanel _meters = new() { IsVisible = false };
    private readonly Button _retry = new() { Name = "GameRetryAction", IsVisible = false };
    private readonly Button _newSession = new() { Name = "GameNewSession", IsVisible = false };
    private readonly ComboBox _saveSlots = new() { Name = "GameSaveSlotChoice", IsVisible = false, Margin = new Thickness(3), MinWidth = 112 };
    private readonly TextBlock _saveSlotStatus = new() { Name = "GameSaveSlotStatus", IsVisible = false, Margin = new Thickness(10, 4), TextWrapping = TextWrapping.Wrap };
    private readonly Button _refreshCheckpoint = new() { Name="GameRefreshCheckpoint", IsVisible = false };
    private readonly Button _saveCheckpoint = new() { IsVisible = false };
    private readonly Button _loadCheckpoint = new() { IsVisible = false };
    private readonly TextBlock _autoSaveStatus = new() { Margin = new Thickness(10, 4), TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBlock _saveStatus = new() { Margin = new Thickness(10, 4), TextWrapping = TextWrapping.Wrap, IsVisible = false };
    internal event EventHandler<RoutedEventArgs>? RetryRequested;
    private readonly Button _pause = new();
    private readonly Button _step = new();
    private readonly Button _stop = new();
    private bool _paused;
    internal event EventHandler<RoutedEventArgs>? PauseRequested;
    internal event EventHandler<RoutedEventArgs>? StepRequested;
    private readonly Button _fitButton;
    private readonly Button _nativeRendererButton;
    private readonly Grid _viewportGrid;
    private SceneMeshBatch? _sceneMesh;
    private SceneMeshPoseCache? _sceneMeshPoseCache;
    private SceneCamera3D? _sceneCamera, _authoredSceneCamera;
    private SceneLighting3D? _sceneLighting;
    private System.Numerics.Vector3 _cameraFollowOrigin;
    private bool _cameraFollowTracking;
    private Scene3DCanvas? _scene3DPreview;

    private bool _scene3DConfigured;
    private ScenePrimitive3D[] _renderedScene3D = [];
    private IReadOnlyDictionary<string, ObjTriangle[]> _scene3DAssets = new Dictionary<string, ObjTriangle[]>();
    internal int NativeScene3DCount => _runtimeService.NativeScene3DCount;
    internal SceneMeshBatch? PreparedSceneMesh => _sceneMesh;

    /// <summary>Load scene meshes and a separate native 3D World, replacing the previous scene.</summary>
    internal void SetScene3D(ForgeSceneManifest? scene) => AttachScene3D(scene, configure: true);

    /// <summary>Bind the view to the 3D world already staged before game callbacks; never reset live simulation.</summary>
    internal void ShowPreparedScene3D(ForgeSceneManifest? scene) => AttachScene3D(scene, configure: false);

    /// <summary>Load presentation state separately from optional explicit native-world replacement.</summary>
    private void AttachScene3D(ForgeSceneManifest? scene, bool configure)
    {
        var items = scene is null ? Array.Empty<ScenePrimitive3D>() : ScenePrimitives3D.Read(scene);
        var stagedAssets = ProjectMeshAssets.Load(_projectDirectory,items);
        var camera=scene is null?null:SceneCamera3D.Read(scene);
        if (configure) _runtimeService.ConfigureScene3D(items,SceneMovementKeys.Read(scene),camera);
        else if (!_runtimeService.CaptureScene3D().Select(p => p.Id).SequenceEqual(items.Select(p => p.Id)))
            throw new InvalidOperationException("Prepared 3D scene differs from the view.");
        ResetSegmentInspector();
        ResetSphereInspector();
        ResetContactInspector();
        _scene3DAssets = stagedAssets;
        _sceneCamera = _authoredSceneCamera = camera;
        _sceneLighting = scene is null ? null : SceneLighting3D.Read(scene);
        _sceneMeshPoseCache = new SceneMeshPoseCache(stagedAssets,_sceneLighting);
        _cameraFollowOrigin = _authoredSceneCamera?.FollowId is Guid follow
            ? items.Single(p=>p.Id==follow).Position : default;
        _scene3DConfigured = true;
        _cameraFollowTracking=false;
        var current=_runtimeService.CaptureScene3D();
        RefreshFollowCamera3D(current,0);
        RebuildScene3D(current);
    }

    /// <summary>Rebuild the shared native/software geometry only when a runtime pose actually changes.</summary>
    private void RefreshScene3D(double elapsed)
    {
        if (!_scene3DConfigured) return;
        var current = _runtimeService.CaptureScene3D();
        bool changed=!ReferenceEquals(current,_renderedScene3D);
        var oldCamera=_sceneCamera;
        if(changed||(_cameraFollowTracking&&elapsed>0&&_authoredSceneCamera is {SmoothSeconds:>0}))
            RefreshFollowCamera3D(current,elapsed);
        if (changed) RebuildScene3D(current);
        else if (oldCamera!=_sceneCamera&&_scene3DPreview is not null)
        {
            _scene3DPreview.Camera=_sceneCamera;
            _scene3DPreview.InvalidateVisual();
        }
    }

    /// <summary>Advance the camera even when meshes are unchanged; scene changes and unavailable targets reset tracking.</summary>
    private void RefreshFollowCamera3D(ScenePrimitive3D[] items,double elapsed)
    {
        if (_authoredSceneCamera is { } camera && camera.FollowId is Guid follow &&
            items.FirstOrDefault(p=>p.Id==follow) is { Enabled:true } target)
        {
            _sceneCamera=camera.TrackDisplacement(target.Position-_cameraFollowOrigin,
                _cameraFollowTracking?_sceneCamera:null,elapsed);
            _cameraFollowTracking=true;
        }
        else
        {
            _sceneCamera=_authoredSceneCamera;
            _cameraFollowTracking=false;
        }
    }

    /// <summary>Keep the software 3D layer beneath the dynamic 2D canvas and reuse unchanged geometry.</summary>
    private void RebuildScene3D(ScenePrimitive3D[] items)
    {
        _renderedScene3D = items;
        _sceneMesh = (_sceneMeshPoseCache ?? throw new InvalidOperationException("Unconfigured 3D mesh cache.")).Build(items);
        if (!_sceneMesh.HasGeometry) _sceneMesh = null;
        if (_sceneMesh is null && _scene3DPreview is not null)
        {
            _viewportGrid.Children.Remove(_scene3DPreview);
            _scene3DPreview = null;
        }
        else if (_sceneMesh is not null)
        {
            if (_scene3DPreview is null)
            {
                _scene3DPreview = new Scene3DCanvas { IsHitTestVisible=false,ClipToBounds=true };
                _viewportGrid.Children.Insert(0,_scene3DPreview);
            }
            _scene3DPreview.Camera = _sceneCamera;
            _scene3DPreview.UsePreparedMesh(items,_scene3DAssets,_sceneLighting,_sceneMesh);
            _scene3DPreview.IsVisible = _nativeHost?.IsVisible != true;
        }
        _canvas.Background = _scene3DPreview is null ? new SolidColorBrush(Color.Parse("#242834")) : Brushes.Transparent;
        SubmittedMeshIndices=0;
        if (!IsNativeRendererVisible)
            _headerText.Text=EditorLocalization.Get(_sceneMesh is null?"RuntimePreviewHeader":"RuntimePreviewHybrid");
    }

    private readonly PreviewMetrics _metrics = new();
    private readonly HudPreviewCanvas _authoredHud = new();
    private readonly NativeRenderSurfaceHost? _nativeHost;
    private bool _nativeRendererActive;
    private readonly ProjectBitmapCache _bitmapCache;
    private readonly SpriteTintCache _spriteTints = new();
    private readonly PreviewSpriteVisualPool _spriteVisuals = new();
    private readonly PreviewVisualFrame _visualFrame = new();
    private SceneTileMap? _tileLayerMap;
    private TileMapCanvas? _backgroundTiles, _foregroundTiles;
    private IReadOnlyList<RuntimeEntitySnapshot> _lastSnapshot = Array.Empty<RuntimeEntitySnapshot>();
    private double _cameraZoom = 1.0;
    private Point _cameraOffset = new(0, 0);
    private bool _isPanning;
    private Point _panStartPointer;
    private Point _panStartOffset;

    /// <summary>
    /// Creates a separate preview surface so the editor workspace remains available while the runtime runs.
    /// </summary>
    public RuntimePreviewWindow(string projectDirectory, EngineRuntimeService runtimeService, SceneCamera camera,
        bool gameMode = false, bool boundGamePreview = false, bool hasUserBehaviour = false)
    {
        // Set the mode before ApplyLanguage can inspect or drain editor-only script diagnostics.
        _gameMode = gameMode;
        _boundGamePreview = boundGamePreview;
        _hasUserBehaviour = hasUserBehaviour;
        _projectDirectory = Path.GetFullPath(projectDirectory);
        _bitmapCache = new ProjectBitmapCache(_projectDirectory, 256L * 1024 * 1024);
        _runtimeService = runtimeService;
        _authoredCamera = camera;
        _cameraZoom = camera.Zoom;
        _followRequested = camera.Target.HasValue;
        Title = EditorLocalization.Get("RuntimePreviewWindowTitle");
        // Use the system UI font with Cyrillic coverage, including in self-contained builds.
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        Width = 960;
        Height = 640;
        MinWidth = 480;
        MinHeight = 320;
        Background = new SolidColorBrush(Color.Parse("#222734"));

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        layout.RowDefinitions.Add(new RowDefinition(new GridLength(1, GridUnitType.Star)));
        var header = new WrapPanel
        {
            Margin = new Thickness(12, 7)
        };
        _fitButton = new Button
        {
            Content = EditorLocalization.Get("ButtonFitView"),
            Padding = new Thickness(8, 3),
            MinWidth = 88
        };
        _fitButton.Click += OnFitViewClick;
        header.Children.Add(_fitButton);
        _nativeRendererButton = new Button
        {
            Content = EditorLocalization.Get("ButtonGpuDiagnostics"),
            Padding = new Thickness(8, 3),
            MinWidth = 112,
            IsEnabled = OperatingSystem.IsWindows()
        };
        _nativeRendererButton.Click += OnNativeRendererClick;
        header.Children.Add(_nativeRendererButton);
        _inspectCameraButton.Click += (_, _) => ToggleCameraInspection();
        header.Children.Add(_inspectCameraButton);
        _headerText = new TextBlock
        {
            Text = EditorLocalization.Get(_sceneMesh is null ? "RuntimePreviewHeader" : "RuntimePreviewHybrid"),
            Foreground = new SolidColorBrush(Color.Parse("#DCE5EF")),
            FontSize = 13, Margin = new Thickness(8, 4), TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        header.Children.Insert(0, _headerText);
        layout.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#222837")),
            Child = header
        });
        _canvas = new Canvas
        {
            Background = new SolidColorBrush(Color.Parse("#242834")),
            ClipToBounds = true
        };
        _canvas.PointerPressed += OnCanvasPointerPressed;
        _canvas.PointerMoved += OnCanvasPointerMoved;
        _canvas.PointerReleased += OnCanvasPointerReleased;
        _canvas.PointerCaptureLost += (_,args)=>{if(_trialDrag?.Pointer==args.Pointer)CancelTrialDrag();};
        _canvas.PointerWheelChanged += OnCanvasPointerWheelChanged;
        _canvas.SizeChanged += OnCanvasSizeChanged;
        _viewportGrid = new Grid();
        _viewportGrid.Children.Add(_canvas);
        _authoredHud.ReadImage = GetBitmap;
        _authoredHud.ReadValue = binding => _metrics.Read(binding.Source) ?? _runtimeService.ReadHudValue(binding);
        _authoredHud.IsElementVisible = id => _runtimeService.IsHudVisible(id);
        _authoredHud.IsButtonEnabled = id => _runtimeService.IsHudButtonEnabled(id);
        _authoredHud.Activated = id => { if (!(_gameMode && _paused)) _runtimeService.QueueHudClick(id); };
        _viewportGrid.Children.Add(_authoredHud);
        _viewportGrid.Children.Add(_inspection);
        if (OperatingSystem.IsWindows())
        {
            _nativeHost = new NativeRenderSurfaceHost(TryCreateNativeRenderer, DestroyNativeRenderer)
            {
                IsVisible = false
            };
            _nativeHost.SizeChanged += OnNativeHostSizeChanged;
            // Attach only when the user explicitly requests GPU diagnostics.
        }
        Grid.SetRow(_viewportGrid, 1);
        layout.Children.Add(_viewportGrid);
        layout.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var controls = new WrapPanel { Margin = new Thickness(10, 4) };
        _physicsButton.Click += (_, _) => TogglePhysics();
        _retry.Click += (_, args) => RetryRequested?.Invoke(this, args);
        _pause.Click += (_, args) => PauseRequested?.Invoke(this, args);
        _step.Click += (_, args) => StepRequested?.Invoke(this, args);
        _stop.Click += (_, _) => Close();
        _followCameraButton.Click += (_, _) => ToggleFollowCamera();
        _followCameraButton.IsEnabled = camera.Target.HasValue;
        foreach (var button in new[] { _pause, _step, _stop, _followCameraButton, _physicsButton, _retry, _newSession, _refreshCheckpoint, _saveCheckpoint, _loadCheckpoint })
        {
            button.Margin = new Thickness(3);
            button.Padding = new Thickness(10, 5);
            controls.Children.Add(button);
            if (button == _retry) controls.Children.Add(_saveSlots);
        }
        BuildGameNavigation(controls);
        _poseComparison.Click+=(_,_)=>OpenPoseComparison();
        controls.Children.Add(_poseComparison);
        _profilerButton.Click += (_, _) => OpenFrameProfiler();
        controls.Children.Add(_profilerButton);
        _triggerTimelineButton.Click += (_, _) => OpenTriggerTimeline();
        controls.Children.Add(_triggerTimelineButton);
        _appearanceComparison.Click+=(_,_)=>OpenAppearanceComparison();
        controls.Children.Add(_appearanceComparison);
        _lightingComparison.Click+=(_,_)=>OpenLightingComparison();
        controls.Children.Add(_lightingComparison);
        _lightingTrial.Click+=(_,_)=>OpenTrialLighting();
        controls.Children.Add(_lightingTrial);
        _trialDragToggle.IsCheckedChanged+=(_,_)=>{if(_trialDragToggle.IsChecked!=true)CancelTrialDrag();};
        controls.Children.Add(_trialDragToggle);
        var footer = new StackPanel();
        BuildLogicDebugger(controls, footer);
        BuildScriptDebugger(controls, footer);
        BuildAnimationInspector(controls, footer);
        footer.Children.Add(_logicText);
        footer.Children.Add(_gameStatus);
        footer.Children.Add(_gameEndingNotice);
        footer.Children.Add(_userBehaviourStatus);
        footer.Children.Add(_saveSlotStatus);
        footer.Children.Add(_saveStatus);
        footer.Children.Add(_autoSaveStatus);
        _meters.Children.Add(_healthMeter);
        _meters.Children.Add(_goalMeter);
        footer.Children.Add(_meters);
        footer.Children.Add(BuildGameAudioOptions());
        footer.Children.Add(controls);
        footer.Children.Add(_movementHint);
        footer.Children.Add(_physicsStats);
        BuildSegmentInspector(footer);
        BuildSphereInspector(footer);
        BuildContactInspector(footer);
        Activated += (_, _) => _runtimeService.SetPreviewFocus(true);
        Deactivated += (_, _) => _runtimeService.SetPreviewFocus(false);
        AddHandler(KeyDownEvent, OnMovementKey, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnMovementKey, RoutingStrategies.Tunnel);
        Grid.SetRow(footer, 2);
        layout.Children.Add(footer);
        KeyDown += OnPreviewShortcut;
        Content = layout;
        ApplyLanguage();
    }

    /// <summary>
    /// Applies the current editor language to the runtime preview window and its controls.
    /// </summary>
    public void ApplyLanguage()
    {
        if (_userBehaviourStatus.IsVisible) _userBehaviourStatus.Text = EditorLocalization.Get("BoundCallbackFault");
        RefreshPhysicsButton();
        _profilerButton.Content=EditorLocalization.Get("FrameProfilerTitle");
        _triggerTimelineButton.Content=EditorLocalization.Get("TriggerTimelineTitle");
        _triggerTimeline?.ApplyLanguage();
        if (_profilerWindow is {} profilerWindow) { profilerWindow.ApplyLanguage(); profilerWindow.Refresh(_profiler!.Snapshot()); _profilerState = null; UpdateFrameProfiler(false, 0); }
        LocalizeSegmentInspector();
        LocalizeSphereInspector();
        LocalizeContactInspector();
        RefreshCameraInspection();
        RefreshLogicDebugger(force: true);
        RefreshScriptDebugger(force: true);
        RefreshAnimationInspector(force: true);
        SetPlaybackState(_paused);
        _movementHint.Text = _runtimeService.ControlledName is { } name
            ? $"{_runtimeService.MovementKeys} / ↑ ← ↓ →   ·   {name}" : _runtimeService.HasScene3DMovement?$"{_runtimeService.MovementKeys} / ↑ ← ↓ →   ·   3D":EditorLocalization.Get("PreviewSelectToMove");
        if (_runtimeService.PlatformControls)
        {
            string keys = _runtimeService.MovementKeys;
            _movementHint.Text = $"{keys[1]} / {keys[3]}  ·  ← →  ·  {_runtimeService.ControlledName}";
        }
        if (_gpuMeshDemo is not null && IsNativeRendererVisible) _movementHint.Text = EditorLocalization.Get("CheckGpu3DHint");
        if (_runtimeService.CanJump) _movementHint.Text += "   ·   " + EditorLocalization.Get("JumpHint");
        RefreshGameDisplayLabels();
        _headerText.Text = IsNativeRendererVisible
            ? EditorLocalization.Format(_gpuMeshDemo is not null ? "RuntimePreviewNative3DRenderer" : _sceneMesh is not null ? "RuntimePreviewNativeHybrid" : "RuntimePreviewNativeRenderer", _runtimeService.RendererBackendName ?? "bgfx")
            : EditorLocalization.Get(_sceneMesh is null ? "RuntimePreviewHeader" : "RuntimePreviewHybrid");
        _fitButton.Content = EditorLocalization.Get("ButtonFitView");
        _followCameraButton.Content = EditorLocalization.Get(FollowingCamera ? "CameraFollowOn" : "CameraFollowOff");
        _nativeRendererButton.Content = _nativeHost?.IsVisible == true
            ? EditorLocalization.Get(_sceneMesh is null ? "Button2DPreview" : "ButtonSoftwarePreview")
            : EditorLocalization.Get("ButtonGpuDiagnostics");
    }

    /// <summary>Reflects editor pause state in the preview without creating a second timer.</summary>
    internal void SetPlaybackState(bool paused)
    {
        if (paused) _metrics.Frame(_runtimeService.Hud, true);
        _paused = paused;
        RefreshSessionDebugger(force:true);
        UpdateFrameProfiler(false, 0);
        RefreshGameAudioLabels();
        RefreshGameControlsLabel();
        RefreshGameNavigationLabels();
        _newSession.Content = EditorLocalization.Get("GameNewSession");
        _refreshCheckpoint.Content=EditorLocalization.Get("GameRefreshCheckpoint");
        _saveCheckpoint.Content = EditorLocalization.Get("GameSaveCheckpoint");
        _loadCheckpoint.Content = EditorLocalization.Get("GameLoadCheckpoint");
        _pause.Content = EditorLocalization.Get(paused ? "ButtonResume" : "ButtonPause") + "  F7";
        _step.Content = EditorLocalization.Get("ButtonStep") + "  F6";
        _step.IsEnabled = paused;
        _stop.Content = EditorLocalization.Get("PreviewStop") + "  Shift+F5";
        RefreshPoseComparison();
    }

    /// <summary>Normalizes keys only inside this window. Physical codes keep WASD working in Russian layout.</summary>
    private void OnMovementKey(object? sender, KeyEventArgs e)
    {
        if(IsSegmentInput(e)||IsSphereInput(e)||IsContactInput(e)||IsLogicDebuggerInput(e))return;
        bool down = e.RoutedEvent == KeyDownEvent;
        // Pause/end menus own keyboard navigation; paused movement input must not consume their keys.
        // SetPreviewFocus(false) already clears all held game keys when entering pause.
        if (_gameMode && (_paused || _runtimeService.GameEnded)) return;
        // Space and Enter activate focused HUD controls instead of firing gameplay keyboard edges.
        if (e.Source is Button button && (button.Tag is Guid || button == _saveCheckpoint || button == _loadCheckpoint) && (e.Key is Key.Space or Key.Enter))
        {
            // A key previously held in the world must still be released after focus moves to a button.
            if (!down)
            {
                if (ReadGraphKey(e) is { } released) _runtimeService.SetGraphKey(released, false);
                if (e.Key == Key.Space) _runtimeService.SetJumpKey(false);
            }
            return;
        }
        if (down && (e.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Meta)) != 0) return;
        bool graphHandled = !(_gameMode && _paused) && ReadGraphKey(e) is { } graphKey && _runtimeService.SetGraphKey(graphKey, down);
        if (_runtimeService.ControlledName is null && !_runtimeService.HasScene3DMovement) { e.Handled = graphHandled; return; }
        if (e.Key == Key.Space && _runtimeService.CanJump)
        {
            _runtimeService.SetJumpKey(down);
            e.Handled = true;
            return;
        }
        int code = SceneMovementKeys.FindSlot(_runtimeService.MovementKeys, e.PhysicalKey, e.Key);
        if (code < 0) { e.Handled = graphHandled; return; }
        _runtimeService.SetMovementKey(code, down);
        e.Handled = true;
    }

    /// <summary>Maps physical alphabetic, digit and navigation keys to stable graph names; logical fallback only when no physical key exists.</summary>
    private static string? ReadGraphKey(KeyEventArgs e)
    {
        string name = e.PhysicalKey == default ? e.Key.ToString() : e.PhysicalKey.ToString();
        if (name.Length == 6 && name.StartsWith("Digit", StringComparison.Ordinal)) name = name[5..];
        else if (name.Length == 2 && name[0] == 'D' && char.IsAsciiDigit(name[1])) name = name[1..];
        else if (name.StartsWith("Arrow", StringComparison.Ordinal)) name = name[5..];
        else if (name == "Return") name = "Enter";
        return ProjectForge.VisualLogic.GraphInputKeys.IsSupported(name) ? name : null;
    }

    /// <summary>Routes playback keys while the preview owns keyboard focus.</summary>
    private void OnPreviewShortcut(object? sender, KeyEventArgs e)
    {
        if(!_gameMode&&e.Key==Key.Escape&&_trialDragToggle.IsChecked==true)
        {
            _trialDragToggle.IsChecked=false;CancelTrialDrag();
        }
        else if (_gameMode && e.Key == Key.Escape) PauseRequested?.Invoke(this, e);
        else if (_gameMode && e.Key == Key.F11) ToggleGameDisplayMode();
        else if (_gameMode) return;
        else if (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.None && _scriptDebugButton.IsVisible) ToggleScriptDebugger();
        else if (e.Key == Key.F9 && e.KeyModifiers == KeyModifiers.None) ToggleCameraInspection();
        else if (e.Key == Key.F8 && e.KeyModifiers == KeyModifiers.None) TogglePhysics();
        else if (e.Key == Key.F7 && e.KeyModifiers == KeyModifiers.None)
            PauseRequested?.Invoke(this, e);
        else if (e.Key == Key.F6 && _paused && e.KeyModifiers == KeyModifiers.None)
            StepRequested?.Invoke(this, e);
        else if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.Shift)
            Close();
        else return;
        e.Handled = true;
    }

    /// <summary>Updates accessible HUD meters from the current world, including after retry or a level transition.</summary>
    private void RefreshGameMeters()
    {
        _healthMeter.IsVisible = _runtimeService.HasHealthZones;
        _healthMeter.Value = _runtimeService.PlayerHealth;
        AutomationProperties.SetName(_healthMeter, EditorLocalization.Format("GameHealth", _runtimeService.PlayerHealth));
        _goalMeter.IsVisible = _runtimeService.GoalCount > 0;
        _goalMeter.Maximum = Math.Max(1, _runtimeService.GoalCount);
        _goalMeter.Value = _runtimeService.CollectedCount;
        AutomationProperties.SetName(_goalMeter, EditorLocalization.Format("GameCount", _runtimeService.CollectedCount, _runtimeService.GoalCount));
        _meters.IsVisible = _healthMeter.IsVisible || _goalMeter.IsVisible;
    }

    /// <summary>
    /// Draws a frame from Transform2D and Sprite2D values read directly from the native ECS World.
    /// </summary>
    public void Render(IReadOnlyList<RuntimeEntitySnapshot> entities, double cameraSeconds = 0, bool frameTick = false, long frameTimestamp = 0)
    {
        long profileView = BeginProfilerView(frameTick);
        CancelTrialDrag();  // A new rendered frame invalidates its captured viewport geometry.
        RefreshScene3D(cameraSeconds);
        RefreshLogicDebugger(forceSession: !frameTick && _paused);
        RefreshScriptDebugger(routeRefresh: !frameTick && _paused);
        RefreshAnimationInspector(force: !frameTick && _paused);
        _authoredHud.SetDocument(_runtimeService.Hud);
        _metrics.Frame(_runtimeService.Hud, _paused || _runtimeService.GameEnded || IsNativeRendererVisible, frameTick, frameTimestamp);
        UpdateFrameProfiler(frameTick, frameTimestamp);
        _authoredHud.RefreshValues();
        _authoredHud.RefreshVisibility();
        _authoredHud.IsVisible = _nativeHost?.IsVisible != true;
        _logicText.Text = _runtimeService.LogicStatus;
        _logicText.IsVisible = !string.IsNullOrEmpty(_logicText.Text);
        _gameStatus.Text = _gameMode && _paused ? EditorLocalization.Get("ButtonPause") + " · Esc" : _runtimeService.GameStatus();
        _gameStatus.IsVisible = !string.IsNullOrEmpty(_gameStatus.Text);
        RefreshGameEndingNotice();
        RefreshGameMeters();
        _retry.IsVisible = _runtimeService.GameEnded;
        // Victory always restarts the launch scene, even after reaching checkpoints.
        _retry.Content = EditorLocalization.Get(_runtimeService.GameWon || _runtimeService.RetryCheckpoint is null ? "GameRetry" : "GameCheckpointRetry");
        RefreshGameSaveControls();
        // Native frames are immutable; copy only caller-owned synthetic lists, not our own camera redraws.
        if (!ReferenceEquals(_lastSnapshot, entities))
            _lastSnapshot = entities is RuntimeSnapshotFrame ? entities : entities.ToArray();
        UpdateFollowCamera(cameraSeconds);
        BeginLightFrame();
        if (IsNativeRendererVisible)
        {
            RenderSprites(cameraSeconds);
            return;
        }
        if (!IsVisible || _canvas.Bounds.Width <= 0 || _canvas.Bounds.Height <= 0)
        {
            return;
        }

        double profileSetup = ProfilerStage(ref profileView);
        _visualFrame.Begin();
        _spriteVisuals.BeginFrame();
        _spriteTints.BeginFrame(retainPrevious: true);
        if (_scene3DPreview is null && !_gameMode) DrawGrid();
        var tileMap = _runtimeService.TileMap;
        if (!ReferenceEquals(_tileLayerMap, tileMap))
        {
            _tileLayerMap = tileMap;
            _backgroundTiles = _foregroundTiles = null;
        }
        if (tileMap.HasBackground) DrawTiles(ref _backgroundTiles, false);
        foreach (var entity in _runtimeService.DrawOrder(_lastSnapshot))
        {
            if (_runtimeService.ShouldDrawRuntimeSprite(entity)) DrawEntity(entity);
        }
        double profileScene = ProfilerStage(ref profileView);
        DrawParticles();
        if (tileMap.HasForeground) DrawTiles(ref _foregroundTiles, true);
        double profileEffects = ProfilerStage(ref profileView);
        DrawLighting();
        DrawPhysics();
        double profileLighting = ProfilerStage(ref profileView);
        _visualFrame.Apply(_canvas.Children);
        _spriteVisuals.EndFrame();
        _spriteTints.EndFrame();
        if (profileView != 0) _profileViewStages = new(profileSetup, profileScene, profileEffects, profileLighting, ProfilerStage(ref profileView));
    }

    /// <summary>Record CPU-side animation work once the view preparation returns.</summary>
    internal void RecordFrameWork(double updateMs, double viewMs)
    {
        _metrics.RecordWork(updateMs, viewMs);
        if (_profiler is {} profiler && profiler.Complete(updateMs, viewMs, TakeProfilerView())) _profilerWindow?.Refresh(profiler.Snapshot());
    }

    /// <summary>
    /// Indicates whether the native GPU diagnostic surface is currently visible.
    /// </summary>
    public bool IsNativeRendererVisible => _nativeRendererActive && _nativeHost?.IsVisible == true;

    /// <summary>
    /// Toggles between the Avalonia 2D preview and the optional native GPU diagnostic surface.
    /// </summary>
    private void OnNativeRendererClick(object? sender, RoutedEventArgs e) => ToggleNativePreview();

    /// <summary>Switches the active preview surface and synchronizes its toolbar.</summary>
    internal void ToggleNativePreview()
    {
        if (_nativeHost is null)
        {
            return;
        }

        var showNative = !_nativeHost.IsVisible;
        if (showNative && !_viewportGrid.Children.Contains(_nativeHost))
        {
            try
            {
                _viewportGrid.Children.Add(_nativeHost);
            }
            catch (Exception error)
            {
                ShowNativeRendererUnavailable(error.Message);
                return;
            }
        }
        _nativeHost.IsVisible = showNative;
        RefreshTrialDragMode();
        RefreshLightingTrial();
        UpdateFrameProfiler(false, 0);
        RefreshCameraInspection();
        RefreshPhysicsButton();
        _canvas.IsVisible = !showNative;
        if(_scene3DPreview is not null)_scene3DPreview.IsVisible=!showNative;
        _authoredHud.IsVisible = !showNative;
        _nativeRendererButton.Content = showNative
            ? EditorLocalization.Get(_sceneMesh is null ? "Button2DPreview" : "ButtonSoftwarePreview")
            : EditorLocalization.Get("ButtonGpuDiagnostics");
        _fitButton.IsEnabled = !showNative;
        if (showNative && _nativeRendererActive)
        {
            _headerText.Text = EditorLocalization.Format(
                _gpuMeshDemo is not null ? "RuntimePreviewNative3DRenderer" : _sceneMesh is not null ? "RuntimePreviewNativeHybrid" : "RuntimePreviewNativeRenderer",
                _runtimeService.RendererBackendName ?? "bgfx");
            if (_gpuMeshDemo is not null) _movementHint.Text = EditorLocalization.Get("CheckGpu3DHint");
        }
        else if (!showNative)
        {
            _headerText.Text = EditorLocalization.Get(_sceneMesh is null ? "RuntimePreviewHeader" : "RuntimePreviewHybrid");
            if (_gpuMeshDemo is not null || _sceneMesh is not null) { SubmittedMeshIndices=0; ApplyLanguage(); }
            Render(_lastSnapshot);
        }
    }

    /// <summary>
    /// Creates the renderer on the native child HWND and falls back cleanly when bgfx is not enabled.
    /// </summary>
    private bool TryCreateNativeRenderer(IntPtr windowHandle)
    {
        var width = Math.Max(1, (int)Math.Ceiling(_nativeHost?.Bounds.Width ?? 640));
        var height = Math.Max(1, (int)Math.Ceiling(_nativeHost?.Bounds.Height ?? 480));
        try
        {
            if (!_runtimeService.TryCreateRenderer(windowHandle, width, height, out var error))
            {
                ShowNativeRendererUnavailable(error);
                return false;
            }
        }
        catch (Exception exception)
        {
            ShowNativeRendererUnavailable(exception.Message);
            return false;
        }

        _nativeRendererActive = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (IsNativeRendererVisible)
            {
                _headerText.Text = EditorLocalization.Format(
                    _gpuMeshDemo is not null ? "RuntimePreviewNative3DRenderer" : _sceneMesh is not null ? "RuntimePreviewNativeHybrid" : "RuntimePreviewNativeRenderer",
                    _runtimeService.RendererBackendName ?? "bgfx");
            }
            if (_gpuMeshDemo is not null && IsNativeRendererVisible)
                _movementHint.Text = EditorLocalization.Get("CheckGpu3DHint");
            _nativeRendererButton.IsEnabled = true;
        });
        return true;
    }

    /// <summary>
    /// Restores the Avalonia preview and reports why the optional native surface could not be used.
    /// </summary>
    private void ShowNativeRendererUnavailable(string error)
    {
        Console.Error.WriteLine($"GPU preview unavailable: {error}");
        _nativeRendererActive = false;
        Dispatcher.UIThread.Post(() =>
        {
            if (_nativeHost is not null)
            {
                _nativeHost.IsVisible = false;
            }
            RefreshPhysicsButton();
            _canvas.IsVisible = true;
            if(_scene3DPreview is not null)_scene3DPreview.IsVisible=true;
            _authoredHud.IsVisible = true;
            RefreshCameraInspection();
            _nativeRendererButton.IsEnabled = false;
            _nativeRendererButton.Content = EditorLocalization.Get("ButtonGpuDiagnostics");
            _fitButton.IsEnabled = true;
            var unavailable = EditorLocalization.Get("RuntimePreviewGpuUnavailable");
            _headerText.Text = unavailable;
            ToolTip.SetTip(_headerText, error);
        });
    }

    /// <summary>
    /// Releases the native graphics device when Avalonia destroys the child surface.
    /// </summary>
    private void DestroyNativeRenderer()
    {
        try
        {
            if (_runtimeService.RendererActive)
            {
                _runtimeService.DestroyRenderer();
            }
        }
        catch (Exception exception)
        {
            _headerText.Text = EditorLocalization.Get("RuntimePreviewGpuUnavailable");
            ToolTip.SetTip(_headerText, exception.Message);
        }
        finally
        {
            ResetNativeLightTexture();
            _gpuTextures.Clear();
            _particleTextures.Clear();
            _textureBytes = 0;
            _nativeRendererActive = false;
        }
    }

    /// <summary>
    /// Keeps the bgfx swap chain synchronized with the hosted child window's client area.
    /// </summary>
    private void OnNativeHostSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (!_nativeRendererActive || _nativeHost is null)
        {
            return;
        }
        try
        {
            _runtimeService.ResizeRenderer(_nativeHost.Bounds.Width, _nativeHost.Bounds.Height);
        }
        catch (Exception exception)
        {
            ShowNativeRendererUnavailable(exception.Message);
            DestroyNativeRenderer();
        }
    }

    /// <summary>
    /// Draws a lightweight world grid behind runtime entities.
    /// </summary>
    private void DrawGrid()
    {
        _gridLayer.Width = _canvas.Bounds.Width;
        _gridLayer.Height = _canvas.Bounds.Height;
        _gridLayer.SetView(_cameraOffset.X, _cameraOffset.Y, _cameraZoom);
        _visualFrame.Add(_gridLayer);
    }

    /// <summary>Retain immutable background/foreground layers until the scene map changes.</summary>
    private void DrawTiles(ref TileMapCanvas? layer, bool foreground)
    {
        layer ??= new TileMapCanvas(_runtimeService.TileMap, CameraCenter, _cameraZoom, GetBitmap, foreground)
            { IsHitTestVisible = false };
        bool resized = layer.Width != _canvas.Bounds.Width || layer.Height != _canvas.Bounds.Height;
        layer.Width = _canvas.Bounds.Width;
        layer.Height = _canvas.Bounds.Height;
        layer.SetView(CameraCenter, _cameraZoom);
        if (resized) layer.InvalidateVisual();
        _visualFrame.Add(layer);
    }

    private readonly PreviewGridLayer _gridLayer = new() { IsHitTestVisible = false };

    /// <summary>Draw the entire grid in one retained visual without allocating controls per line.</summary>
    private sealed class PreviewGridLayer : Control
    {
        private readonly Pen _minor = new(new SolidColorBrush(Color.Parse("#303543")), 1);
        private readonly Pen _axis = new(new SolidColorBrush(Color.Parse("#586172")), 1.5);
        private double _x, _y, _zoom = 1;

        /// <summary>Invalidate only when the camera moves or zooms.</summary>
        internal void SetView(double x, double y, double zoom)
        {
            if ((_x, _y, _zoom) == (x, y, zoom)) return;
            (_x, _y, _zoom) = (x, y, zoom);
            InvalidateVisual();
        }

        /// <summary>Align grid axes to the same camera origin as sprites.</summary>
        public override void Render(DrawingContext context)
        {
            double w = Bounds.Width, h = Bounds.Height, spacing = 80 * _zoom;
            double ox = w / 2 + _x, oy = h / 2 + _y;
            if (!(spacing > 0)) return;
            for (double x = ox - Math.Floor(ox / spacing) * spacing; x <= w; x += spacing)
                context.DrawLine(Math.Abs(x - ox) < .5 ? _axis : _minor, new Point(x, 0), new Point(x, h));
            for (double y = oy - Math.Floor(oy / spacing) * spacing; y <= h; y += spacing)
                context.DrawLine(Math.Abs(y - oy) < .5 ? _axis : _minor, new Point(0, y), new Point(w, y));
        }
    }

    /// <summary>
    /// Draws one native ECS entity using its current transform and optional project-local sprite.
    /// </summary>
    private void DrawEntity(RuntimeEntitySnapshot entity)
    {
        var transform = entity.Transform;
        var appearance = entity.Presentation ?? SceneSpritePresentation.Default;
        var position = appearance.Position(transform, CameraCenter);
        var viewport = _canvas.Bounds.Size;
        var center = new Point(viewport.Width / 2 + _cameraOffset.X + position.X * _cameraZoom,
            viewport.Height / 2 + _cameraOffset.Y + position.Y * _cameraZoom);
        // Software markers are clamped to this maximum regardless of asset, scale, crop or rotation.
        // A far-off-screen object cannot contribute to the clipped Canvas, so don't decode its image.
        const double limit = SpritePreviewGeometry.PreviewMarkerLimit;
        if (!SpritePreviewGeometry.MayIntersectViewport(center, limit, limit, viewport)) return;
        var bitmap = entity.SpriteAssetPath is null ? null : GetBitmap(entity.SpriteAssetPath);
        var pixels = SceneSpriteRegion.Pixels(bitmap, entity.Region);
        if (!pixels.HasValue) bitmap = null;
        var size = SpritePreviewGeometry.BaseSize(pixels);
        var width = Math.Clamp(size.Width * transform.ScaleX * _cameraZoom, 8, limit);
        var height = Math.Clamp(size.Height * transform.ScaleY * _cameraZoom, 8, limit);
        // Recheck with the actual marker dimensions; near-edge rotations and parallax remain conservative.
        if (!SpritePreviewGeometry.MayIntersectViewport(center, width, height, viewport)) return;
        bool tintUnavailable = false;
        if (bitmap is not null)
        {
            bitmap = _spriteTints.Get(bitmap, appearance.TintRgb);
            tintUnavailable = bitmap is null;
        }
        string fallback = bitmap is not null ? "" : tintUnavailable ? EditorLocalization.Get("SpriteTintUnavailable") :
            entity.SpriteAssetPath is null ? entity.Name : EditorLocalization.Get("PreviewMissingSprite");
        var marker = _spriteVisuals.Update(entity.Id, bitmap, entity.Region, fallback, appearance,
            width, height, transform.RotationDegrees, center, entity.HasMaterial);
        _visualFrame.Add(marker);
    }

    /// <summary>
    /// Zooms around the mouse position so the world point under the cursor remains stationary.
    /// </summary>
    private void OnCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        CancelTrialDrag();
        if (_canvas.Bounds.Width <= 0 || _canvas.Bounds.Height <= 0) return;
        if (FollowingCamera)
        {
            _cameraZoom = Math.Clamp(_cameraZoom * Math.Pow(1.15, e.Delta.Y), _runtimeService.TileMap.Cells.Count>0 ? 0.01 : 0.15, 4.0);
            Render(_lastSnapshot);
            e.Handled = true;
            return;
        }
        var pointer = e.GetPosition(_canvas);
        var center = new Point(_canvas.Bounds.Width / 2, _canvas.Bounds.Height / 2);
        var worldX = (pointer.X - center.X - _cameraOffset.X) / _cameraZoom;
        var worldY = (pointer.Y - center.Y - _cameraOffset.Y) / _cameraZoom;
        var nextZoom = Math.Clamp(_cameraZoom * Math.Pow(1.15, e.Delta.Y), _runtimeService.TileMap.Cells.Count>0 ? 0.01 : 0.15, 4.0);
        _cameraZoom = nextZoom;
        _cameraOffset = new Point(
            pointer.X - center.X - worldX * nextZoom,
            pointer.Y - center.Y - worldY * nextZoom);
        Render(_lastSnapshot);
        e.Handled = true;
    }

    /// <summary>
    /// Begins middle-button camera panning without interacting with the runtime scene.
    /// </summary>
    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if(_trialDrag is not null){CancelTrialDrag();e.Handled=true;return;}
        if(e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed&&TryBeginTrialDrag(e.GetPosition(_canvas),e.Pointer))
        {e.Handled=true;return;}
        if (e.GetCurrentPoint(_canvas).Properties.IsRightButtonPressed && !_gameMode && !IsNativeRendererVisible)
        {
            ShowPreviewMenu(e.GetPosition(_canvas));
            e.Handled = true;
            return;
        }
        if (!e.GetCurrentPoint(_canvas).Properties.IsMiddleButtonPressed) return;
        ReleaseFollowCamera();
        _isPanning = true;
        _panStartPointer = e.GetPosition(_canvas);
        _panStartOffset = _cameraOffset;
        e.Pointer.Capture(_canvas);
        e.Handled = true;
    }

    /// <summary>
    /// Updates the preview camera offset while the middle mouse button is held.
    /// </summary>
    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if(_trialDrag?.Pointer==e.Pointer){UpdateTrialDrag(e.GetPosition(_canvas));e.Handled=true;return;}
        if (!_isPanning) return;
        _cameraOffset = _panStartOffset + (e.GetPosition(_canvas) - _panStartPointer);
        Render(_lastSnapshot);
        e.Handled = true;
    }

    /// <summary>
    /// Ends camera panning and releases pointer capture.
    /// </summary>
    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if(_trialDrag?.Pointer==e.Pointer&&!e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed)
        {FinishTrialDrag(e.GetPosition(_canvas));e.Handled=true;return;}
        if (!_isPanning) return;
        _isPanning = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    /// <summary>
    /// Re-renders the last native ECS snapshot after the preview window is resized.
    /// </summary>
    private void OnCanvasSizeChanged(object? sender, SizeChangedEventArgs e) => Render(_lastSnapshot);

    /// <summary>
    /// Fits every current runtime entity into the preview viewport.
    /// </summary>
    private void OnFitViewClick(object? sender, RoutedEventArgs e)
    {
        ReleaseFollowCamera();
        var tileBounds = _runtimeService.TileMap.WorldBounds;
        if (_lastSnapshot.Count == 0 && tileBounds is null)
        {
            _cameraZoom = 1.0;
            _cameraOffset = new Point(0, 0);
            Render(_lastSnapshot);
            return;
        }

        var positions = _lastSnapshot.Select(item => (X: item.Transform.PositionX, Y: item.Transform.PositionY)).ToArray();
        if (tileBounds is Rect tiles)
            positions = positions.Concat([(tiles.X, tiles.Y), (tiles.Right, tiles.Bottom)]).ToArray();
        var minX = positions.Min(point => point.X);
        var maxX = positions.Max(point => point.X);
        var minY = positions.Min(point => point.Y);
        var maxY = positions.Max(point => point.Y);
        var spanX = Math.Max(128, maxX - minX + 128);
        var spanY = Math.Max(128, maxY - minY + 128);
        _cameraZoom = Math.Clamp(
            Math.Min((_viewportGrid.Bounds.Width - 64) / spanX, (_viewportGrid.Bounds.Height - 64) / spanY),
            tileBounds is not null ? 0.01 : 0.15, 4.0);
        _cameraOffset = new Point(
            -(minX + maxX) * 0.5 * _cameraZoom,
            -(minY + maxY) * 0.5 * _cameraZoom);
        Render(_lastSnapshot);
    }

    /// <summary>
    /// Loads a bounded PNG/JPEG texture from the validated Assets/Sprites project directory.
    /// </summary>
    private Bitmap? GetBitmap(string assetPath) => _bitmapCache.Get(assetPath);

    /// <summary>Detach world visuals before replacing the native world or disposing decoded images.</summary>
    private void ClearWorldVisuals()
    {
        _visualFrame.Clear(_canvas.Children);
        BeginLightFrame();
        _spriteVisuals.Clear();
        _spriteTints.BeginFrame();
        _tileLayerMap = null;
        _backgroundTiles = _foregroundTiles = null;
        _particleLayer = null;
        _physicsLayer = null;
        if (_lightOverlay is not null) _lightOverlay.Source = null;
        _lightOverlay = null;
    }

    /// <summary>After detaching world controls, release HUD images, derived tints and decoded sources in that order.</summary>
    private void ReleaseSceneTextures()
    {
        _authoredHud.ClearDocument();
        _spriteTints.Dispose();
        _bitmapCache.Dispose();
    }

    /// <summary>
    /// Releases cached GPU-backed/decoded image resources when the preview window closes.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        _exchangeClosed=true;
        _runtimeService.SetCSharpExchangeEnabled(false);
        CancelTrialDrag();
        CloseFrameProfiler();
        CloseTriggerTimeline();
        ClearWorldVisuals();
        DisposeLightBitmap();
        ReleaseSceneTextures();
        _lastSnapshot = Array.Empty<RuntimeEntitySnapshot>();
        DestroyNativeRenderer();
        if (_gameMode)
        {
            _gameTimer?.Stop();
            _runtimeService.Dispose();
        }
        base.OnClosed(e);
    }
}
