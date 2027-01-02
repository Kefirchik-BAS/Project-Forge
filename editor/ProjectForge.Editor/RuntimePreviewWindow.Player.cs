using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using ProjectForge.VisualLogic;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private bool _gameMode;
#if FORGE_EDITOR_TEST
    // Exact active-scene identity for window smoke tests; game chrome is intentionally stable.
    internal Guid? GameSceneIdForTest { get; private set; }
    internal PreviewCheckpoint? GameCheckpointForTest=>_runtimeService.CaptureCheckpoint();
    internal bool GameCheckpointRefreshAvailableForTest=>_runtimeService.CheckpointRefreshAvailable;
    internal GraphSessionState GameSessionStateForTest=>_runtimeService.SessionState;
    internal EngineRuntimeService GameRuntimeForTest=>_runtimeService;
#endif
    private bool _boundGamePreview, _hasUserBehaviour;
    private bool _hasSaveSlot, _gameSaveFailed, _saveStorageAvailable, _newSessionConfirming, _overwriteConfirming, _slotReviewAvailable;
    private string? _selectedSlotSummary;
    private Func<string?>? _describeCurrentCheckpoint;
    private bool AutoSlotSelected => _saveSlots.SelectedIndex == CheckpointSaveStore.SlotCount;

    /// <summary>Only standalone pause/end menus expose explicit checkpoint controls.</summary>
    private void RefreshGameSaveControls()
    {
        bool show = _gameMode && !_gameSaveFailed && (_paused || _runtimeService.GameEnded);
        _saveCheckpoint.IsVisible = _loadCheckpoint.IsVisible = _saveSlots.IsVisible = _saveSlotStatus.IsVisible = show;
        // A victorious run already exposes the existing fresh-run action; avoid a duplicate button.
        _newSession.IsVisible=show&&!_runtimeService.GameWon;
        _gameAudioOptions.IsVisible=show;
        RefreshGameNavigation();
        _newSession.IsEnabled=_newSession.IsVisible&&!_newSessionConfirming&&!_overwriteConfirming&&!_gameExitConfirming;
        _saveSlots.IsEnabled=!_newSessionConfirming&&!_overwriteConfirming&&!_gameExitConfirming;
        _refreshCheckpoint.IsVisible=show&&!AutoSlotSelected&&_runtimeService.HasCheckpoint;
        _refreshCheckpoint.IsEnabled=_refreshCheckpoint.IsVisible&&_paused&&!_runtimeService.GameEnded&&
            !_newSessionConfirming&&!_overwriteConfirming&&!_gameExitConfirming&&!_gameControlsOpen&&_runtimeService.CheckpointRefreshAvailable;
        _saveCheckpoint.IsEnabled = show && _saveStorageAvailable && _slotReviewAvailable && !AutoSlotSelected && _runtimeService.HasCheckpoint && !_newSessionConfirming && !_overwriteConfirming && !_gameExitConfirming;
        _loadCheckpoint.IsEnabled = show && _hasSaveSlot && !_newSessionConfirming && !_overwriteConfirming && !_gameExitConfirming;
        if (show)
        {
            string summary=_selectedSlotSummary??EditorLocalization.Get("GameSaveSlotEmpty");
            if(!AutoSlotSelected)
            {
                summary+="\n"+(_describeCurrentCheckpoint?.Invoke() is {} place?EditorLocalization.Format("GameSlotCurrent",place):EditorLocalization.Get("GameSlotNoCurrent"));
                string progress=DescribeCurrentCheckpointProgress();
                if(progress.Length!=0)summary+="\n"+progress;
            }
            if(_saveSlotStatus.Text!=summary)_saveSlotStatus.Text=summary;
        }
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
    internal static RuntimePreviewWindow OpenGame(string path, string? saveRoot = null, bool allowPackagedCSharp = false,
        CheckpointSave? initialSave=null,Guid? expectedProjectId=null,bool persistPlayerOptions=false,GameBriefingReview? briefingReview=null)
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
        if(expectedProjectId is {} expected&&project.ProjectId!=expected)
            throw new InvalidDataException(EditorLocalization.Get("GameLaunchProjectChanged"));
        briefingReview?.RequireCurrent(project,catalog);
        if (allowPackagedCSharp && CSharpExportPackage.IsOwnGameBundle(path) &&
            (SceneCSharpBehaviour.HasBindings(catalog) || Directory.Exists(Path.Combine(Path.GetDirectoryName(path)!, CSharpExportPackage.Folder))))
            return CSharpExportPackage.Open(path, saveRoot,initialSave,expectedProjectId,persistPlayerOptions,briefingReview);
        if (SceneCSharpBehaviour.HasBindings(catalog))
        {
            throw new InvalidDataException(EditorLocalization.Get("BoundExportUnsupported"));
        }
        return OpenPreparedGame(project, catalog, graphs, project.DefaultScene ?? throw new InvalidDataException("Missing startup scene."), saveRoot,initialSave:initialSave,persistPlayerOptions:persistPlayerOptions);
    }

    /// <summary>Construct the same playable runtime for a saved catalog; only the explicitly approved child supplies C# attachments.</summary>
    internal static RuntimePreviewWindow OpenPreparedGame(ForgeProjectManifest project, ForgeSceneManifest[] catalog,
        Dictionary<Guid, SceneGraphAsset> graphs, Guid startScene, string? saveRoot,
        Action<ForgeSceneManifest, EngineRuntimeService>? attach = null, bool preview = false,CheckpointSave? initialSave=null,bool persistPlayerOptions=false)
    {
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var launchScene = catalog.Single(level => level.SceneId == startScene);
        QuestJournalEntry[] journal=catalog.Any(level=>SceneHud.Read(level).Texts.Any(t=>t.QuestReference is not null))?
            QuestJournalCatalog.Read(project,catalog,graphs.ToDictionary(pair=>pair.Key,pair=>pair.Value.Document)):[];
        var (scene, initialCheckpoint) = initialSave is null
            ? (launchScene,(PreviewCheckpoint?)null)
            : GameCheckpointPersistence.Restore(project.ProjectId,catalog,initialSave);

        // Create a fresh world for each run. Never write simulation changes back to the project.
        EngineRuntimeService StartWorld(ForgeSceneManifest level, PreviewCheckpoint? checkpoint, GraphSessionState? session,int masterVolume,SavedWorldObject[]? worldObjects=null)
        {
            var player = ScenePlayer.Read(level);
            var world = EngineRuntimeService.StartScene(directory, level.Entities,
                level.Entities.FirstOrDefault(e => e.Id == player.Id), player.Speed,
                SceneMovementKeys.Read(level), checkpoint, graphs.GetValueOrDefault(level.SceneId)?.Compiled, QuestJournalCatalog.Resolve(SceneHud.Read(level),journal), session, SceneTileMap.Read(level), SceneDepthSort.Read(level), SceneLighting2D.Ambient(level), ScenePrimitives3D.Read(level), SceneCamera3D.Read(level), project.Materials, deferBehaviourSignals: attach is not null && level.Entities.Any(e => SceneCSharpBehaviour.Read(e) is { GraphBridge: true }),masterAudioVolume:masterVolume,sceneId:level.SceneId,worldObjects:worldObjects);
            try { world.ConfigureGameInputLabels(level,graphs.GetValueOrDefault(level.SceneId)?.Document);attach?.Invoke(level, world); world.CompleteBehaviourAttachment(); world.RestoreWorldObjects(); return world; }
            catch { world.Dispose(); throw; }
        }

        GamePlayerPreferencesStore? preferencesStore=persistPlayerOptions&&!preview
            ? new(saveRoot??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),project.ProjectId):null;
        bool preferencesUnavailable=false;
        var authoredWindow=preview?null:project.GameWindow;
        var defaults=new GamePlayerPreferences(FullScreen:authoredWindow?.FullScreen==true);
        var preferences=preferencesStore?.Load(out preferencesUnavailable,defaults)??defaults;
        var runtime = StartWorld(scene, initialCheckpoint,
            initialCheckpoint is null?ForgeSessionDefaults.CreateSession(project):null,preferences.EffectiveVolume);
        try
        {
            var game = new RuntimePreviewWindow(directory, runtime, SceneCamera.Read(scene),
                gameMode: true, boundGamePreview: preview, hasUserBehaviour: attach is not null)
            {
                _gameDisplayName = ReadGameDisplayName(project.Name)
            };
            if(authoredWindow is {} authored)
            {
                authored.Validate();
                game.Width=authored.Width;
                game.Height=authored.Height;
                game.WindowState=preferences.FullScreen?WindowState.FullScreen:WindowState.Normal;
            }
            game.ConfigureGamePlayerPreferences(preferencesStore,preferences,preferencesUnavailable);
            game.RefreshGameDisplayLabels();
            game.SetAuthoredGameEnding(scene);
            game.ShowPreparedScene3D(scene);
            game.EnableGameMode(project, scene, launchScene, catalog, StartWorld, saveRoot);
#if FORGE_EDITOR_TEST
            game.GameSceneIdForTest=scene.SceneId;
#endif
            return game;
        }
        catch { runtime.Dispose(); throw; }
    }

    /// <summary>Use the shared runtime without editor tools, grid or debug controls.</summary>
    private void EnableGameMode(ForgeProjectManifest project, ForgeSceneManifest current, ForgeSceneManifest launchScene, ForgeSceneManifest[] catalog,
        Func<ForgeSceneManifest, PreviewCheckpoint?, GraphSessionState?,int,SavedWorldObject[]?, EngineRuntimeService> startWorld, string? saveRoot)
    {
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
        _describeCurrentCheckpoint=()=>_runtimeService.CurrentCheckpointZone is Guid zone?DescribeCheckpoint(catalog,current.SceneId,zone):null;
        void CheckSaveSlot()
        {
            _slotReviewAvailable=false;_hasSaveSlot=false;
            try
            {
                if(SelectedStore() is not {} store){_selectedSlotSummary=EditorLocalization.Get("GameSlotUnavailable");return;}
                var review=store.Review();_slotReviewAvailable=true;_hasSaveSlot=review.Occupied;
                _selectedSlotSummary=DescribeSlot(review,project.ProjectId,catalog,AutoSlotSelected);
            }
            catch(Exception error) when(IsSaveError(error))
            { _selectedSlotSummary=EditorLocalization.Get("GameSlotUnavailable"); }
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
        bool failed = false,menuEnded=false;
        void ReplaceWorld(ForgeSceneManifest level, PreviewCheckpoint? checkpoint, GraphSessionState? session,SavedWorldObject[]? worldObjects=null)
        {
#if FORGE_EDITOR_TEST
            GameSceneIdForTest=null;
#endif
            try
            {
                ClearWorldVisuals();
                // The budget belongs to the current level, not every texture ever visited in this game.
                // Same-level retry/checkpoint keeps its already decoded sources.
                if (current.SceneId != level.SceneId) ReleaseSceneTextures();
                _runtimeService.Dispose();
                _runtimeService = startWorld(level, checkpoint, session,RequestedGameMasterVolume,worldObjects);
                current = level;
                SetAuthoredGameEnding(level);
                menuEnded=false;
                ObserveUserBehaviourDiagnostics();
                SetPlaybackState(false);
                ResetSceneCamera(SceneCamera.Read(level));
                ShowPreparedScene3D(level);
                ApplyLanguage();
                _runtimeService.SetPreviewFocus(true);
                clock.Restart();
                Render(_runtimeService.CaptureSnapshot());
#if FORGE_EDITOR_TEST
                GameSceneIdForTest=level.SceneId;
#endif
            }
            catch (Exception error)
            {
                failed = true;
                _gameSaveFailed = true;
                RefreshGameSaveControls();
                timer.Stop();
                _gameStatus.IsVisible = true;
                _gameEndingNotice.IsVisible=false;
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
            if(_runtimeService.GameEnded&&!menuEnded){menuEnded=true;CheckSaveSlot();}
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
                try
                {
                    ReplaceWorld(catalog.Single(level => level.SceneId == destination), null, _runtimeService.SessionState,_runtimeService.CaptureWorldObjects());
                }
                catch(InvalidDataException error)
                {
                    failed=true;_gameSaveFailed=true;timer.Stop();
                    _autoSaveStatus.Text=EditorLocalization.Format("GameAutosaveFailed",error.Message);
                    _autoSaveStatus.IsVisible=true;RefreshGameSaveControls();
                }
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
            if (failed || _gameExitConfirming || _gameControlsOpen || _newSessionConfirming || _overwriteConfirming || _runtimeService.GameEnded) return;
            if (!_paused) { _saveStatus.Text = ""; CheckSaveSlot(); }
            _runtimeService.SetPaused(!_paused);
            SetPlaybackState(!_paused);
            _runtimeService.SetPreviewFocus(!_paused);
            clock.Restart();
            Render(_runtimeService.CaptureSnapshot());
        };
        _refreshCheckpoint.Click+=(_,_) =>
        {
            if(failed||_gameExitConfirming||_gameControlsOpen||_newSessionConfirming||_overwriteConfirming||AutoSlotSelected||!_paused||_runtimeService.GameEnded)return;
            _saveStatus.Text=EditorLocalization.Get(_runtimeService.TryRefreshCheckpoint()?
                "GameCheckpointRefreshDone":"GameCheckpointRefreshUnavailable");
            RefreshGameSaveControls();
        };
        _saveCheckpoint.Click += async (_, _) =>
        {
            if (failed || _gameExitConfirming || _newSessionConfirming || _overwriteConfirming || AutoSlotSelected || !(_paused || _runtimeService.GameEnded) || SelectedStore() is not { } saves ||
                _runtimeService.CaptureCheckpoint() is not { } checkpoint) return;
            var original=_runtimeService;int selection=_saveSlots.SelectedIndex;
            var replacement=GameCheckpointPersistence.Capture(project.ProjectId,current.SceneId,checkpoint);
            try
            {
                var review=saves.Review();
                if(review.Occupied)
                {
                    _overwriteConfirming=true;RefreshGameSaveControls();
                    if(!await ConfirmSlotOverwriteAsync(EditorLocalization.Format("GameSaveSlot",selection+1),
                        DescribeSlot(review,project.ProjectId,catalog,false),
                        DescribeCheckpoint(catalog,replacement.SceneId,replacement.ZoneId)+"\n"+DescribeSnapshot(replacement)))return;
                    if(!IsVisible||failed||!ReferenceEquals(original,_runtimeService)||selection!=_saveSlots.SelectedIndex||!(_paused||_runtimeService.GameEnded))return;
                }
                saves.SaveReviewed(replacement,review);
                _saveStatus.Text=EditorLocalization.Get("GameSaveDone");
            }
            catch(CheckpointSlotChangedException){_saveStatus.Text=EditorLocalization.Get("GameSlotChanged");}
            catch(Exception error) when(IsSaveError(error)){_saveStatus.Text=EditorLocalization.Format("GameSaveFailed",error.Message);}
            finally{_overwriteConfirming=false;if(IsVisible&&!failed){CheckSaveSlot();RefreshGameSaveControls();}}
        };
        _loadCheckpoint.Click += (_, _) =>
        {
            if (failed || _gameExitConfirming || _newSessionConfirming || _overwriteConfirming || !(_paused || _runtimeService.GameEnded) || SelectedStore() is not { } saves) return;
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
                CheckSaveSlot();RefreshGameSaveControls();
            }
        };
        void StartNewSession()
        {
            // Clear previous-run notifications only; no manual or automatic save file is deleted or rewritten here.
            _saveStatus.Text="";_autoSaveStatus.Text="";_autoSaveStatus.IsVisible=false;
            _userBehaviourStatus.Text="";_userBehaviourStatus.IsVisible=false;
            CheckSaveSlot();
            ReplaceWorld(launchScene,null,ForgeSessionDefaults.CreateSession(project));
        }
        _newSession.Click+=async(_,_)=>
        {
            if(failed||_gameExitConfirming||_newSessionConfirming||_overwriteConfirming||!(_paused||_runtimeService.GameEnded)||_runtimeService.GameWon)return;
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
            if (failed || _gameExitConfirming || _newSessionConfirming || _overwriteConfirming || !_runtimeService.GameEnded) return;
            if (_runtimeService.GameWon)
                StartNewSession();
            else
                ReplaceWorld(current, _runtimeService.RetryCheckpoint, _runtimeService.RetryEntrySession(),_runtimeService.RetryEntryWorldObjects());
        };
    }
}
