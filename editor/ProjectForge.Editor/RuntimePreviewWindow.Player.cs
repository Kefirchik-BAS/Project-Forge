using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using ProjectForge.VisualLogic;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private bool _gameMode;
    private bool _boundGamePreview, _hasUserBehaviour;
    private bool _hasSaveSlot, _gameSaveFailed, _saveStorageAvailable, _newSessionConfirming;
    private bool AutoSlotSelected => _saveSlots.SelectedIndex == CheckpointSaveStore.SlotCount;

    /// <summary>Only standalone pause/end menus expose explicit checkpoint controls.</summary>
    private void RefreshGameSaveControls()
    {
        bool show = _gameMode && !_gameSaveFailed && (_paused || _runtimeService.GameEnded);
        _saveCheckpoint.IsVisible = _loadCheckpoint.IsVisible = _saveSlots.IsVisible = _saveSlotStatus.IsVisible = show;
        // A victorious run already exposes the existing fresh-run action; avoid a duplicate button.
        _newSession.IsVisible=show&&!_runtimeService.GameWon;
        _newSession.IsEnabled=_newSession.IsVisible&&!_newSessionConfirming;
        _saveCheckpoint.IsEnabled = show && _saveStorageAvailable && !AutoSlotSelected && _runtimeService.HasCheckpoint;
        _loadCheckpoint.IsEnabled = show && _hasSaveSlot;
        if (show) _saveSlotStatus.Text = EditorLocalization.Get(_hasSaveSlot
            ? AutoSlotSelected ? "GameAutosaveSlotUsed" : "GameSaveSlotUsed" : "GameSaveSlotEmpty");
        _saveStatus.IsVisible = show && !string.IsNullOrEmpty(_saveStatus.Text);
    }

    /// <summary>Local save failures remain in the pause menu without breaking gameplay.</summary>
    private static bool IsSaveError(Exception error) => error is IOException or InvalidDataException or
        UnauthorizedAccessException or ArgumentException or NotSupportedException;
    private PreviewFrameClock? _gameTimer;

    /// <summary>Persist isolated user-script faults separately from pause, objective and victory text, which refresh every frame.</summary>
    private void ObserveUserBehaviourDiagnostics()
    {
        if (!_hasUserBehaviour) return;
        var diagnostics = _runtimeService.DrainBehaviourDiagnostics();
        if (diagnostics.Length == 0) return;
        foreach (var diagnostic in diagnostics.Take(32))
            Console.Error.WriteLine($"C# {diagnostic.Type} [{diagnostic.Entity.Value:D}] {diagnostic.Callback}: {diagnostic.Message}");
        _userBehaviourStatus.Text = EditorLocalization.Get("BoundCallbackFault");
        _userBehaviourStatus.IsVisible = true;
    }

    /// <summary>Load the project before opening a window. Only data loading runs off the UI thread.</summary>
    internal static RuntimePreviewWindow OpenGame(string path, string? saveRoot = null, bool allowPackagedCSharp = false)
    {
        var (project, catalog, graphs) = Task.Run(async () =>
        {
            var service = new ProjectService();
            var manifest = await service.OpenAsync(path);
            var levels = await service.LoadSceneCatalogAsync(manifest);
            ProjectService.ValidateSceneTransitions(levels);
            var logic = await ProjectService.LoadSceneGraphsAsync(manifest, levels);
            return (manifest, levels, logic);
        }).GetAwaiter().GetResult();
        if (allowPackagedCSharp && CSharpExportPackage.IsOwnGameBundle(path) &&
            (SceneCSharpBehaviour.HasBindings(catalog) || Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, CSharpExportPackage.Folder))))
            return CSharpExportPackage.Open(path, saveRoot);
        if (SceneCSharpBehaviour.HasBindings(catalog))
        {
            throw new InvalidDataException(EditorLocalization.Get("BoundExportUnsupported"));
        }
        return OpenPreparedGame(project, catalog, graphs, project.DefaultScene ?? throw new InvalidDataException("Missing startup scene."), saveRoot);
    }

    /// <summary>Construct the same playable runtime for a saved catalog; only the explicitly approved child supplies C# attachments.</summary>
    internal static RuntimePreviewWindow OpenPreparedGame(ForgeProjectManifest project, ForgeSceneManifest[] catalog,
        Dictionary<Guid, SceneGraphAsset> graphs, Guid startScene, string? saveRoot,
        Action<ForgeSceneManifest, EngineRuntimeService>? attach = null, bool preview = false)
    {
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var scene = catalog.Single(level => level.SceneId == startScene);

        // Create a fresh world for each run. Never write simulation changes back to the project.
        EngineRuntimeService StartWorld(ForgeSceneManifest level, PreviewCheckpoint? checkpoint, GraphSessionState? session)
        {
            var player = ScenePlayer.Read(level);
            var world = EngineRuntimeService.StartScene(directory, level.Entities,
                level.Entities.FirstOrDefault(e => e.Id == player.Id), player.Speed,
                SceneMovementKeys.Read(level), checkpoint, graphs.GetValueOrDefault(level.SceneId)?.Compiled, SceneHud.Read(level), session, SceneTileMap.Read(level), SceneDepthSort.Read(level), SceneLighting2D.Ambient(level), ScenePrimitives3D.Read(level), SceneCamera3D.Read(level), project.Materials, deferBehaviourSignals: attach is not null && level.Entities.Any(e => SceneCSharpBehaviour.Read(e) is { GraphBridge: true }));
            try { attach?.Invoke(level, world); world.CompleteBehaviourAttachment(); return world; }
            catch { world.Dispose(); throw; }
        }

        var runtime = StartWorld(scene, null, null);
        try
        {
            var game = new RuntimePreviewWindow(directory, runtime, SceneCamera.Read(scene),
                gameMode: true, boundGamePreview: preview, hasUserBehaviour: attach is not null)
            {
                Title = preview ? EditorLocalization.Get("BoundPreviewTitle") + " · " + project.Name : project.Name
            };
            game.ShowPreparedScene3D(scene);
            game.EnableGameMode(project, scene, catalog, StartWorld, saveRoot);
            return game;
        }
        catch { runtime.Dispose(); throw; }
    }

    /// <summary>Use the shared runtime without editor tools, grid or debug controls.</summary>
    private void EnableGameMode(ForgeProjectManifest project, ForgeSceneManifest current, ForgeSceneManifest[] catalog,
        Func<ForgeSceneManifest, PreviewCheckpoint?, GraphSessionState?, EngineRuntimeService> startWorld, string? saveRoot)
    {
        string projectName = project.Name;
        var launchScene = current;
        // A standalone game uses a fixed local application-data slot, not its exported Data directory.
        var appData = saveRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _saveStorageAvailable = Path.IsPathFullyQualified(appData);
        _saveSlots.ItemsSource = Enumerable.Range(1, CheckpointSaveStore.SlotCount)
            .Select(slot => EditorLocalization.Format("GameSaveSlot", slot)).Append(EditorLocalization.Get("GameAutosaveSlot")).ToArray();
        _saveSlots.SelectedIndex = 0;
        GameCheckpointAutosave? autosave = _saveStorageAvailable
            ? new(CheckpointSaveStore.Autosave(appData, project.ProjectId), project.ProjectId) : null;
        CheckpointSaveStore? SelectedStore() => !_saveStorageAvailable ? null : AutoSlotSelected
            ? CheckpointSaveStore.Autosave(appData, project.ProjectId)
            : _saveSlots.SelectedIndex is >= 0 and < CheckpointSaveStore.SlotCount
                ? new(appData, project.ProjectId, _saveSlots.SelectedIndex + 1) : null;
        void CheckSaveSlot()
        {
            try { _hasSaveSlot = SelectedStore()?.Exists() == true; }
            catch (Exception error) when (IsSaveError(error))
            {
                _hasSaveSlot = false;
                _saveStatus.Text = EditorLocalization.Format("GameSaveFailed", error.Message);
            }
        }
        CheckSaveSlot();
        _saveSlots.SelectionChanged += (_, _) =>
        {
            _saveStatus.Text = "";
            CheckSaveSlot();
            RefreshGameSaveControls();
        };
        DetachSegmentInspector();
        DetachSphereInspector();
        DetachContactInspector();
        var layout = (Grid)Content!;
        layout.Children[0].IsVisible = false;
        foreach (var control in new Control[] { _pause, _step, _stop, _followCameraButton, _physicsButton, _movementHint, _logicDebugButton, _logicDebugPanel, _scriptDebugButton, _scriptDebugPanel, _animationDebugButton, _animationDebugPanel })
            control.IsVisible = false;
        _canvas.PointerPressed -= OnCanvasPointerPressed;
        _canvas.PointerWheelChanged -= OnCanvasPointerWheelChanged;
        var clock = new Stopwatch();
        var timer = new PreviewFrameClock(this);
        _gameTimer = timer;
        bool failed = false;
        void ReplaceWorld(ForgeSceneManifest level, PreviewCheckpoint? checkpoint, GraphSessionState? session)
        {
            try
            {
                ClearWorldVisuals();
                // The budget belongs to the current level, not every texture ever visited in this game.
                // Same-level retry/checkpoint keeps its already decoded sources.
                if (current.SceneId != level.SceneId) ReleaseSceneTextures();
                _runtimeService.Dispose();
                _runtimeService = startWorld(level, checkpoint, session);
                current = level;
                ObserveUserBehaviourDiagnostics();
                SetPlaybackState(false);
                ResetSceneCamera(SceneCamera.Read(level));
                ShowPreparedScene3D(level);
                ApplyLanguage();
                Title = (_boundGamePreview ? EditorLocalization.Get("BoundPreviewTitle") + " · " : "") + projectName + " · " + level.Name;
                _runtimeService.SetPreviewFocus(true);
                clock.Restart();
                Render(_runtimeService.CaptureSnapshot());
            }
            catch (Exception error)
            {
                failed = true;
                _gameSaveFailed = true;
                RefreshGameSaveControls();
                timer.Stop();
                _gameStatus.IsVisible = true;
                _gameStatus.Text = EditorLocalization.Format("GameSceneFailed", error.Message);
                _retry.IsVisible = false;
                _meters.IsVisible = false;
                _logicText.IsVisible = false;
                // Close remains available through the operating system window controls.
            }
        }
        timer.Tick += (_, _) =>
        {
            double elapsed = clock.Elapsed.TotalSeconds;
            clock.Restart();
            if (_paused || _runtimeService.GameEnded) return;
            long updateStart = Stopwatch.GetTimestamp();
            var frame = _runtimeService.Update(elapsed);
            double updateMs = Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds;
            _runtimeService.DrainTriggerEvents();
            ObserveUserBehaviourDiagnostics();
            // The observer runs outside the simulation and before a possible scene transition.
            try
            {
                if (autosave is null && SceneCheckpointAutosave.Read(current) && _runtimeService.HasCheckpoint)
                {
                    _autoSaveStatus.Text = EditorLocalization.Get("GameAutosaveUnavailable");
                    _autoSaveStatus.IsVisible = true;
                }
                else if (autosave?.Observe(_runtimeService, current) == true)
                {
                    _autoSaveStatus.Text = EditorLocalization.Get("GameAutosaveDone");
                    _autoSaveStatus.IsVisible = true;
                    if (AutoSlotSelected) CheckSaveSlot();
                }
            }
            catch (Exception error) when (IsSaveError(error))
            {
                _autoSaveStatus.Text = EditorLocalization.Format("GameAutosaveFailed", error.Message);
                _autoSaveStatus.IsVisible = true;
            }
            if (_runtimeService.PendingScene is Guid destination)
            {
                ReplaceWorld(catalog.Single(level => level.SceneId == destination), null, _runtimeService.SessionState);
                return;
            }
            long viewStart = Stopwatch.GetTimestamp();
            Render(_runtimeService.CaptureSnapshot(), frame.StepsExecuted / 60.0, frameTick: true, frameTimestamp: updateStart);
            RecordFrameWork(updateMs, Stopwatch.GetElapsedTime(viewStart).TotalMilliseconds);
        };
        Opened += (_, _) =>
        {
            _runtimeService.SetPreviewFocus(true);
            ObserveUserBehaviourDiagnostics();
            Render(_runtimeService.CaptureSnapshot());
            clock.Start();
            timer.Start();
        };
        PauseRequested += (_, _) =>
        {
            if (failed || _newSessionConfirming || _runtimeService.GameEnded) return;
            if (!_paused) { _saveStatus.Text = ""; CheckSaveSlot(); }
            _runtimeService.SetPaused(!_paused);
            SetPlaybackState(!_paused);
            _runtimeService.SetPreviewFocus(!_paused);
            clock.Restart();
            Render(_runtimeService.CaptureSnapshot());
        };
        _saveCheckpoint.Click += (_, _) =>
        {
            if (failed || _newSessionConfirming || AutoSlotSelected || !(_paused || _runtimeService.GameEnded) || SelectedStore() is not { } saves ||
                _runtimeService.CaptureCheckpoint() is not { } checkpoint) return;
            try
            {
                saves.Save(GameCheckpointPersistence.Capture(project.ProjectId, current.SceneId, checkpoint));
                _hasSaveSlot = true;
                _saveStatus.Text = EditorLocalization.Get("GameSaveDone");
            }
            catch (Exception error) when (IsSaveError(error))
            { _saveStatus.Text = EditorLocalization.Format("GameSaveFailed", error.Message); }
            RefreshGameSaveControls();
        };
        _loadCheckpoint.Click += (_, _) =>
        {
            if (failed || _newSessionConfirming || !(_paused || _runtimeService.GameEnded) || SelectedStore() is not { } saves) return;
            try
            {
                // All file, project and scene validation happens before disposing the current World.
                var (level, checkpoint) = GameCheckpointPersistence.Restore(project.ProjectId, catalog, saves.Load());
                _saveStatus.Text = "";
                ReplaceWorld(level, checkpoint, null);
            }
            catch (Exception error) when (IsSaveError(error))
            {
                _saveStatus.Text = EditorLocalization.Format("GameLoadFailed", error.Message);
                RefreshGameSaveControls();
            }
        };
        void StartNewSession()
        {
            // Clear previous-run notifications only; no manual or automatic save file is deleted or rewritten here.
            _saveStatus.Text="";_autoSaveStatus.Text="";_autoSaveStatus.IsVisible=false;
            _userBehaviourStatus.Text="";_userBehaviourStatus.IsVisible=false;
            CheckSaveSlot();
            ReplaceWorld(launchScene,null,null);
        }
        _newSession.Click+=async(_,_)=>
        {
            if(failed||_newSessionConfirming||!(_paused||_runtimeService.GameEnded)||_runtimeService.GameWon)return;
            var original=_runtimeService;
            _newSessionConfirming=true;RefreshGameSaveControls();
            try
            {
                if(!await ConfirmNewSessionAsync()||!IsVisible||failed||!ReferenceEquals(original,_runtimeService)||!(_paused||_runtimeService.GameEnded))return;
                StartNewSession();
            }
            finally{_newSessionConfirming=false;if(IsVisible&&!failed)RefreshGameSaveControls();}
        };
        RetryRequested += (_, _) =>
        {
            if (failed || _newSessionConfirming || !_runtimeService.GameEnded) return;
            if (_runtimeService.GameWon)
                StartNewSession();
            else
                ReplaceWorld(current, _runtimeService.RetryCheckpoint, _runtimeService.RetryEntrySession());
        };
    }
}
