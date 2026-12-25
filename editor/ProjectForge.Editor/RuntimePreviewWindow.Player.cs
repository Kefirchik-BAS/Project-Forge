using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private bool _gameMode;
    private DispatcherTimer? _gameTimer;

    /// <summary>Load the project before opening a window. Only data loading runs off the UI thread.</summary>
    internal static RuntimePreviewWindow OpenGame(string path)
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
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var scene = catalog.Single(level => level.SceneId == project.DefaultScene);

        // Create a fresh world for each run. Never write simulation changes back to the project.
        EngineRuntimeService StartWorld(ForgeSceneManifest level, PreviewCheckpoint? checkpoint, GraphSessionState? session)
        {
            var player = ScenePlayer.Read(level);
            return EngineRuntimeService.StartScene(directory, level.Entities,
                level.Entities.FirstOrDefault(e => e.Id == player.Id), player.Speed,
                SceneMovementKeys.Read(level), checkpoint, graphs.GetValueOrDefault(level.SceneId)?.Compiled, SceneHud.Read(level), session);
        }

        var game = new RuntimePreviewWindow(directory, StartWorld(scene, null, null), SceneCamera.Read(scene))
        {
            Title = project.Name,
            _gameMode = true
        };
        game.EnableGameMode(project.Name, scene, catalog, StartWorld);
        return game;
    }

    /// <summary>Use the shared runtime without editor tools, grid or debug controls.</summary>
    private void EnableGameMode(string projectName, ForgeSceneManifest current, ForgeSceneManifest[] catalog,
        Func<ForgeSceneManifest, PreviewCheckpoint?, GraphSessionState?, EngineRuntimeService> startWorld)
    {
        var layout = (Grid)Content!;
        layout.Children[0].IsVisible = false;
        foreach (var control in new Control[] { _pause, _step, _stop, _followCameraButton, _physicsButton, _movementHint, _logicDebugButton, _logicDebugPanel })
            control.IsVisible = false;
        _canvas.PointerPressed -= OnCanvasPointerPressed;
        _canvas.PointerWheelChanged -= OnCanvasPointerWheelChanged;
        var clock = new Stopwatch();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _gameTimer = timer;
        bool failed = false;
        void ReplaceWorld(ForgeSceneManifest level, PreviewCheckpoint? checkpoint, GraphSessionState? session)
        {
            try
            {
                _runtimeService.Dispose();
                _runtimeService = startWorld(level, checkpoint, session);
                current = level;
                ResetSceneCamera(SceneCamera.Read(level));
                ApplyLanguage();
                Title = projectName + " · " + level.Name;
                _runtimeService.SetPreviewFocus(true);
                clock.Restart();
                Render(_runtimeService.CaptureSnapshot());
            }
            catch (Exception error)
            {
                failed = true;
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
            _runtimeService.Update(elapsed);
            _runtimeService.DrainTriggerEvents();
            if (_runtimeService.PendingScene is Guid destination)
            {
                ReplaceWorld(catalog.Single(level => level.SceneId == destination), null, _runtimeService.SessionState);
                return;
            }
            Render(_runtimeService.CaptureSnapshot());
        };
        Opened += (_, _) =>
        {
            _runtimeService.SetPreviewFocus(true);
            Render(_runtimeService.CaptureSnapshot());
            clock.Start();
            timer.Start();
        };
        PauseRequested += (_, _) =>
        {
            if (failed || _runtimeService.GameEnded) return;
            _runtimeService.SetPaused(!_paused);
            SetPlaybackState(!_paused);
            _runtimeService.SetPreviewFocus(!_paused);
            clock.Restart();
            Render(_runtimeService.CaptureSnapshot());
        };
        RetryRequested += (_, _) =>
        {
            if (failed || !_runtimeService.GameEnded) return;
            ReplaceWorld(current, _runtimeService.RetryCheckpoint, null);
        };
    }
}
