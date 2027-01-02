using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private DirectoryInfo? _gpuCheckFolder;

    /// <summary>Starts the regular runtime or a modal hardware check through the same rendering path.</summary>
    private void StartPreview(string projectDirectory, ForgeSceneEntity[] entities, bool diagnostic, PreviewCheckpoint? checkpoint = null, ForgeSceneManifest? runtimeScene = null, GraphSessionState? session = null, bool diagnostic3D = false, RuntimePreviewPlacement? placement = null, ProjectForge.Gameplay.SavedWorldObject[]? worldObjects=null)
    {
        var level = runtimeScene ?? _currentScene;
        var player = ScenePlayer.Read(level);
        var controlled = diagnostic ? entities[1] :
            entities.FirstOrDefault(entity => entity.Id == (player.Id ?? (level?.SceneId == _currentScene?.SceneId ? _selectedEntityId : null)));
        // Selection-based fallback must not override a decoration's authored behaviour.
        if (!diagnostic && player.Id is null && controlled is not null && (SceneDecorBehaviour.Read(controlled).HasValue||ForgeSceneTransform2D.PersistWorld(controlled)))
            controlled = null;
        var hud=diagnostic?null:SceneHud.Read(level);
        if(hud?.Texts.Any(t=>t.QuestReference is not null)==true&&_currentProject is {} journalProject&&_runtimeCatalog is {} journalScenes&&_runtimeGraphs is {} journalGraphs)
            hud=QuestJournalCatalog.Resolve(hud,QuestJournalCatalog.Read(journalProject,journalScenes,journalGraphs.ToDictionary(pair=>pair.Key,pair=>pair.Value.Document)));
        _runtimeService = EngineRuntimeService.StartScene(projectDirectory, entities, controlled,
            diagnostic ? ScenePlayer.DefaultSpeed : player.Speed,
            diagnostic ? SceneMovementKeys.Default : SceneMovementKeys.Read(level), checkpoint,
            !diagnostic && level is not null ? _runtimeGraphs?.GetValueOrDefault(level.SceneId)?.Compiled : null,
            hud, session, diagnostic ? null : SceneTileMap.Read(level), !diagnostic && SceneDepthSort.Read(level), diagnostic ? 100 : SceneLighting2D.Ambient(level),
            diagnostic || level is null ? null : ScenePrimitives3D.Read(level),
            diagnostic || level is null ? null : SceneCamera3D.Read(level),
            diagnostic ? null : _currentProject?.Materials,sceneId:diagnostic?null:level?.SceneId,worldObjects:worldObjects);
        _runtimePreview = new RuntimePreviewWindow(projectDirectory, _runtimeService,
            diagnostic ? SceneCamera.Default : SceneCamera.Read(level));
        // The native ABI still owns one live world at a time; restore only transient window geometry
        // before showing its replacement. New F5 sessions and diagnostics keep their normal defaults.
        if (!diagnostic && placement is { } remembered)
        {
            _runtimePreview.Width = Math.Clamp(remembered.Width, _runtimePreview.MinWidth, _runtimePreview.MaxWidth);
            _runtimePreview.Height = Math.Clamp(remembered.Height, _runtimePreview.MinHeight, _runtimePreview.MaxHeight);
            _runtimePreview.WindowStartupLocation = WindowStartupLocation.Manual;
            _runtimePreview.Position = remembered.Position;
            _runtimePreview.WindowState = remembered.State;
        }
        if (diagnostic3D) _runtimePreview.Enable3DDiagnostic();
        else if (!diagnostic)
        {
            _runtimePreview.ShowPreparedScene3D(level);
            if(level is not null)
            {
                _runtimePreview.EnableSessionKeyCatalog(SceneSessionKeyCatalog.Collect(_runtimeGraphs?.GetValueOrDefault(level.SceneId)?.Document,SceneHud.Read(level),level.Entities));
                var runtime=_runtimeService;
                Func<RuntimePoseTransfer[],RuntimePoseTransferResult>? transfer=null;
                Func<Guid,bool>? trialAllowed=null;
                Func<RuntimeAppearanceTransfer[],RuntimePoseTransferResult>? appearanceTransfer=null;
                Func<Guid,bool>? appearanceTrialAllowed=null;
                Func<RuntimeLightingTransfer,RuntimePoseTransferResult>? lightingTransfer=null;
                Func<RuntimeLightingTrialTarget,bool>? lightingTrialAllowed=null;
                if(_currentProject is {} project&&_currentScene?.SceneId==level.SceneId)
                {
                    transfer=request=>ApplyCapturedRuntimePoses(project,level,runtime,request);
                    trialAllowed=id=>CanTrialRuntimePose(project,level,runtime,id);
                    appearanceTransfer=request=>ApplyCapturedRuntimeAppearances(project,level,runtime,request);
                    appearanceTrialAllowed=id=>CanTrialRuntimeAppearance(project,level,runtime,id);
                    lightingTransfer=request=>ApplyCapturedRuntimeLighting(project,level,runtime,request);
                    lightingTrialAllowed=target=>CanTrialRuntimeLighting(project,level,runtime,target);
                }
                // Source navigation from a portal destination requires a separate explicit
                // scene switch after exact saved-source verification; never save/discard a draft.
                if (_currentProject is { } sourceProject && _currentScene is { } sourceScene &&
                    _runtimeGraphs?.GetValueOrDefault(level.SceneId) is { } graph)
                {
                    var preview = _runtimePreview;
                    string digest = graph.Digest;
                    string? otherScene = sourceScene.SceneId == level.SceneId ? null : level.Name;
                    preview.EnableLogicSourceNavigation(node => OpenRuntimeGraphNodeAsync(
                        sourceProject, sourceScene, level, runtime, preview, digest, node), otherScene);
                }
                _runtimePreview.EnablePoseComparison(level,transfer,trialAllowed,appearanceTransfer,appearanceTrialAllowed,lightingTransfer,lightingTrialAllowed);
            }
        }
        _runtimePreview.PauseRequested += OnPauseRuntimeClick;
        _runtimePreview.StepRequested += OnStepRuntimeClick;
        _runtimePreview.Closed += OnPreviewClosed;
        if (diagnostic)
        {
            _ = _runtimePreview.ShowDialog(this);
            _runtimePreview.ToggleNativePreview();
        }
        else _runtimePreview.Show(this);
        _runtimePreview.Render(_runtimeService.CaptureSnapshot());

        _runtimeClock.Restart();
        _lastRuntimeTimestamp = 0;
        _lastRuntimeStatusTimestamp = 0;
        _runtimeFrameCount = 0;
        _runtimeFixedStepCount = 0;
        _runtimePaused = false;
        _runtimeTimer = new PreviewFrameClock(_runtimePreview);
        _runtimeTimer.Tick += OnRuntimeTick;
        _runtimeTimer.Start();

        RunPreviewButton.IsEnabled = false;
        SetProjectStartSceneButton.IsEnabled = false;
        RenameSceneButton.IsEnabled = false;
        SceneArchiveButton.IsEnabled = false;
        PauseRuntimeButton.IsEnabled = true;
        PauseRuntimeButton.Content = EditorLocalization.Get("ButtonPause");
        StepRuntimeButton.IsEnabled = false;
        StopRuntimeButton.IsEnabled = true;
        SetStatus($"{EditorLocalization.Get("PreviewActiveCount")} {_runtimeService.ActiveObjectCount}");
        RefreshFirstProjectGuideContext();
    }

    /// <summary>Creates a temporary scene without altering the project list or any user scene.</summary>
    private void OnGpuCheckClick(object? sender, RoutedEventArgs args) => LaunchGpuCheck(false);

    /// <summary>Runs a temporary 3D GPU sample without creating or changing any project.</summary>
    private void OnGpu3DCheckClick(object? sender, RoutedEventArgs args) => LaunchGpuCheck(true);

    private void LaunchGpuCheck(bool mesh)
    {
        if (_runtimeService is not null || _currentProject is not null || _switching) return;
        try
        {
            GpuCheckMessage.Text = "";
            _gpuCheckFolder = Directory.CreateTempSubdirectory("ForgeGpu-");
            var directory = _gpuCheckFolder.FullName;
            Directory.CreateDirectory(Path.Combine(directory, "Assets", "Sprites"));
            const string asset = "Assets/Sprites/forge.png";
            using (var input = AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")))
            using (var output = File.Create(Path.Combine(directory, asset)))
                input.CopyTo(output);

            var objects = new ForgeSceneEntity[3];
            for (int i = 0; i < objects.Length; i++)
            {
                var entity = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = $"Forge {i + 1}" };
                var scale = i == 1 ? 2.0 : 1.25;
                var transform = new ForgeTransform2D((i - 1) * 145, 0, (i - 1) * 25, scale, scale);
                objects[i] = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(entity, transform), asset);
            }
            StartPreview(directory, objects, true, diagnostic3D: mesh);
        }
        catch (Exception error)
        {
            StopRuntime();
            GpuCheckMessage.Text = error.Message;
        }
    }

    /// <summary>Removes only the private temporary directory allocated for this check.</summary>
    private void CleanupGpuCheck()
    {
        var folder = _gpuCheckFolder;
        _gpuCheckFolder = null;
        if (folder is null) return;
        try { folder.Delete(true); }
        catch (IOException error) { GpuCheckMessage.Text = error.Message; }
        catch (UnauthorizedAccessException error) { GpuCheckMessage.Text = error.Message; }
    }
}
