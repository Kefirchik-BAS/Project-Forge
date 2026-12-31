using System.Globalization;
using System.Text.Json;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

/// <summary>Scene-local player identity and speed, independent of transient selection.</summary>
internal readonly record struct ScenePlayer(Guid? Id, double Speed)
{
    internal const double DefaultSpeed = 180;
    private const string IdKey = "forge.player.entity";
    private const string SpeedKey = "forge.player.speed";

    /// <summary>Detect even an orphaned authored assignment before an empty-scene bootstrap can replace it.</summary>
    internal static bool HasAuthoredSettings(ForgeSceneManifest scene) =>
        scene.Settings?.ContainsKey(IdKey) == true || scene.Settings?.ContainsKey(SpeedKey) == true;

    /// <summary>Accepts both newly assigned values and JSON read back from disk.</summary>
    internal static ScenePlayer Read(ForgeSceneManifest? scene)
    {
        if (scene?.Settings is not { } settings || !settings.TryGetValue(IdKey, out var raw) ||
            !Guid.TryParse(raw?.ToString(), out var id) || !scene.Entities.Any(e => e.Id == id))
            return new(null, DefaultSpeed);
        settings.TryGetValue(SpeedKey, out var value);
        var speed = value switch
        {
            double number => number,
            JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetDouble(out var n) => n,
            _ => DefaultSpeed
        };
        return new(id, speed is >= 1 and <= 10000 ? speed : DefaultSpeed);
    }

    /// <summary>Copies the settings dictionary so undo snapshots retain their original player.</summary>
    internal ForgeSceneManifest Write(ForgeSceneManifest scene)
    {
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (Id is Guid id)
        {
            settings[IdKey] = id.ToString("D");
            settings[SpeedKey] = Speed;
        }
        else
        {
            settings.Remove(IdKey);
            settings.Remove(SpeedKey);
        }
        return scene with { Settings = settings };
    }
}

public partial class MainWindow
{
    /// <summary>Displays the current assignment and preserves the speed when changing player.</summary>
    private void RefreshPlayer()
    {
        RefreshMovementKeys();
        CheckpointAutosaveInput.IsEnabled = _currentScene is not null;
        CheckpointAutosaveInput.IsChecked = SceneCheckpointAutosave.Read(_currentScene);
        var player = ScenePlayer.Read(_currentScene);
        var entity = _currentScene?.Entities.FirstOrDefault(item => item.Id == player.Id);
        PlayerName.Text = entity is null ? EditorLocalization.Get("PlayerAuto") :
            entity.Name + (entity.Enabled ? "" : EditorLocalization.Get("PlayerDisabled"));
        PlayerSpeed.Text = player.Speed.ToString("G", CultureInfo.CurrentCulture);
        PlayerSpeed.IsEnabled = AssignPlayer.IsEnabled = _selectedEntityId.HasValue;
        ClearPlayer.IsEnabled = player.Id.HasValue;
        AssignPlayer.Content = EditorLocalization.Get(player.Id.HasValue && player.Id == _selectedEntityId
            ? "ApplySpeed" : "ChoosePlayer");
        RefreshPlayerCameraSetup();
    }

    /// <summary>Enable standalone checkpoint autosave for this scene as one undoable edit.</summary>
    private void OnCheckpointAutosaveClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue)
        {
            RefreshPlayer();
            return;
        }
        bool enabled = CheckpointAutosaveInput.IsChecked == true;
        if (enabled == SceneCheckpointAutosave.Read(_currentScene)) return;
        RememberScene();
        _currentScene = SceneCheckpointAutosave.Write(_currentScene, enabled);
        RefreshPlayer();
        SetStatus(EditorLocalization.Get("CheckpointAutosaveUpdated"));
    }

    /// <summary>Assigns the selected object for the next run or restores selection-based control.</summary>
    private void OnPlayerClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        var next = new ScenePlayer(null, ScenePlayer.DefaultSpeed);
        if (sender != ClearPlayer)
        {
            if (_selectedEntityId is not Guid id) return;
            if (!double.TryParse(PlayerSpeed.Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var speed) || speed is not (>= 1 and <= 10000))
            {
                SetStatus(EditorLocalization.Get("PlayerSpeedError"));
                PlayerSpeed.Focus();
                PlayerSpeed.SelectAll();
                return;
            }
            next = new(id, speed);
        }
        var previous=ScenePlayer.Read(_currentScene);
        if (next == previous) return;
        RememberScene();
        _currentScene = next.Write(_currentScene);
        RefreshParameterMenu(_currentScene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
        RefreshPlayer();
        RefreshDecorBehaviour(_currentScene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
        if(previous.Id!=next.Id)RefreshHierarchy(preserveFilter:true,selectionIds:SelectedIds());
        SetStatus(EditorLocalization.Get("PlayerUpdated"));
    }
}
