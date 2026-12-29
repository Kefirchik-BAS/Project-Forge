using System.Globalization;
using System.Text.Json;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

/// <summary>Scene-local 2D preview camera target and initial zoom; no target means free navigation.</summary>
internal readonly record struct SceneCamera(Guid? Target, double Zoom, CameraProfile Profile = default)
{
    internal static readonly SceneCamera Default = new(null, 1);
    private const string TargetKey = "forge.camera.target";
    private const string ZoomKey = "forge.camera.zoom";

    /// <summary>Do not replace orphaned authored camera settings when bootstrapping a first player.</summary>
    internal static bool HasAuthoredSettings(ForgeSceneManifest scene) =>
        scene.Settings?.ContainsKey(TargetKey) == true || scene.Settings?.ContainsKey(ZoomKey) == true ||
        scene.Settings?.ContainsKey(CameraProfile.Key) == true;

    /// <summary>Reads a valid scene reference and bounded zoom, including JSON-loaded settings.</summary>
    internal static SceneCamera Read(ForgeSceneManifest? scene)
    {
        if (scene?.Settings is not { } settings || !settings.TryGetValue(TargetKey, out var raw) ||
            !Guid.TryParse(raw?.ToString(), out var id) || !scene.Entities.Any(e => e.Id == id))
            return Default;
        settings.TryGetValue(ZoomKey, out var value);
        var zoom = value switch
        {
            double number => number,
            JsonElement json when json.ValueKind == JsonValueKind.Number && json.TryGetDouble(out var n) => n,
            _ => 1.0
        };
        return new(id, zoom is >= 0.15 and <= 4 ? zoom : 1, CameraProfile.Read(settings));
    }

    /// <summary>Copies settings for undo; clearing the camera removes both authored values.</summary>
    internal ForgeSceneManifest Write(ForgeSceneManifest scene)
    {
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (Target is Guid id)
        {
            if (!scene.Entities.Any(e => e.Id == id) || Zoom is not (>= 0.15 and <= 4))
                throw new ArgumentException("Invalid camera target or zoom.");
            settings[TargetKey] = id.ToString("D");
            settings[ZoomKey] = Zoom;
            Profile.Write(settings);
        }
        else
        {
            settings.Remove(TargetKey);
            settings.Remove(ZoomKey);
            settings.Remove(CameraProfile.Key);
        }
        return scene with { Settings = settings };
    }
}

public partial class MainWindow
{
    /// <summary>Reflects active scene camera assignment independently of the controlled player.</summary>
    private void RefreshCamera()
    {
        var camera = SceneCamera.Read(_currentScene);
        var target = _currentScene?.Entities.FirstOrDefault(e => e.Id == camera.Target);
        CameraTarget.Text = target is null ? EditorLocalization.Get("CameraFree") :
            target.Name + (target.Enabled ? "" : EditorLocalization.Get("PlayerDisabled"));
        SetCameraDraft(camera.Profile);
        CameraZoomInput.Text = camera.Zoom.ToString("G", CultureInfo.CurrentCulture);
        CameraZoomInput.IsEnabled = AssignCamera.IsEnabled = _selectedEntityId.HasValue;
        ClearCamera.IsEnabled = camera.Target.HasValue;
        AssignCamera.Content = EditorLocalization.Get(camera.Target.HasValue && camera.Target == _selectedEntityId
            ? "CameraApplyZoom" : "CameraAssign");
        // Clearing or assigning a camera can change the combined setup's availability without a selection change.
        RefreshPlayerCameraSetup();
    }

    /// <summary>Sets the selected target or clears the follow assignment in one undoable edit.</summary>
    private void OnCameraClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        var next = SceneCamera.Default;
        if (sender != ClearCamera)
        {
            if (_selectedEntityId is not Guid id) return;
            if (!double.TryParse(CameraZoomInput.Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var zoom) || zoom is not (>= 0.15 and <= 4))
            {
                SetStatus(EditorLocalization.Get("CameraZoomError"));
                CameraZoomInput.Focus();
                CameraZoomInput.SelectAll();
                return;
            }
            if (!ReadCameraDraft(out var profile))
            {
                CameraOptions.IsExpanded = true;
                SetStatus(EditorLocalization.Get("CameraProfileError"));
                return;
            }
            next = new(id, zoom, profile);
        }
        if (next == SceneCamera.Read(_currentScene)) return;
        RememberScene();
        _currentScene = next.Write(_currentScene);
        RefreshParameterMenu(_currentScene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
        RefreshCamera();
        RenderScene();
        SetStatus(EditorLocalization.Get("CameraUpdated"));
    }
}
