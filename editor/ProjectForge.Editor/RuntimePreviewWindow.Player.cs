using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private bool _gameMode;
    private DispatcherTimer? _gameTimer;

    /// <summary>Load the project before opening a window. Only data loading runs off the UI thread.</summary>
    internal static RuntimePreviewWindow OpenGame(string path)
    {
        var (project, scene) = Task.Run(async () =>
        {
            var service = new ProjectService();
            var manifest = await service.OpenAsync(path);
            return (manifest, await service.LoadMainSceneAsync(manifest));
        }).GetAwaiter().GetResult();
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var player = ScenePlayer.Read(scene);

        // Create a fresh world for each run. Never write simulation changes back to the project.
        EngineRuntimeService StartWorld()
        {
            var world = new EngineRuntimeService(directory, scene.Entities);
            try
            {
                var actor = scene.Entities.FirstOrDefault(e => e.Id == player.Id);
                world.ConfigureMovement(actor, player.Speed, SceneMovementKeys.Read(scene));
                return world;
            }
            catch { world.Dispose(); throw; }
        }

        var game = new RuntimePreviewWindow(directory, StartWorld(), SceneCamera.Read(scene))
        {
            Title = project.Name,
            _gameMode = true
        };
        game.EnableGameMode(StartWorld);
        return game;
    }

    /// <summary>Use the shared runtime without editor tools, grid or debug controls.</summary>
    private void EnableGameMode(Func<EngineRuntimeService> startWorld)
    {
        var layout = (Grid)Content!;
        layout.Children[0].IsVisible = false;
        foreach (var control in new Control[] { _pause, _step, _stop, _followCameraButton, _physicsButton, _movementHint })
            control.IsVisible = false;
        _canvas.PointerPressed -= OnCanvasPointerPressed;
        _canvas.PointerWheelChanged -= OnCanvasPointerWheelChanged;
        var clock = new Stopwatch();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _gameTimer = timer;
        timer.Tick += (_, _) =>
        {
            double elapsed = clock.Elapsed.TotalSeconds;
            clock.Restart();
            if (_paused || _runtimeService.GameEnded) return;
            _runtimeService.Update(elapsed);
            _runtimeService.DrainTriggerEvents();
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
            if (_runtimeService.GameEnded) return;
            _runtimeService.SetPaused(!_paused);
            SetPlaybackState(!_paused);
            _runtimeService.SetPreviewFocus(!_paused);
            clock.Restart();
            Render(_runtimeService.CaptureSnapshot());
        };
        RetryRequested += (_, _) =>
        {
            if (!_runtimeService.GameEnded) return;
            _runtimeService.Dispose();
            _runtimeService = startWorld();
            _runtimeService.SetPreviewFocus(true);
            clock.Restart();
            Render(_runtimeService.CaptureSnapshot());
        };
    }
}
