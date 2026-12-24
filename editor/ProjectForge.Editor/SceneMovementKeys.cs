using Avalonia.Input;
using Avalonia.Interactivity;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Scene-local primary movement bindings; arrows are permanent alternatives.</summary>
internal static class SceneMovementKeys
{
    internal const string Default = "WASD";
    private const string SettingsKey = "forge.input.move_keys";

    /// <summary>Accepts four different physical Latin letter keys, ordered up, left, down, right.</summary>
    internal static bool TryNormalize(string? value, out string keys)
    {
        keys = Default;
        if (value is null || value.Length > 32) return false;
        var compact = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (compact.Length != 4 || compact.Any(c => !char.IsAsciiLetter(c))) return false;
        var normalized = compact.ToUpperInvariant();
        if (normalized.Distinct().Count() != 4) return false;
        keys = normalized;
        return true;
    }

    /// <summary>Reads valid settings from a fresh or JSON-loaded scene; old scenes use WASD.</summary>
    internal static string Read(ForgeSceneManifest? scene)
    {
        if (scene?.Settings is not { } settings || !settings.TryGetValue(SettingsKey, out var raw))
            return Default;
        var text = raw switch
        {
            string value => value,
            JsonElement json when json.ValueKind == JsonValueKind.String => json.GetString(),
            _ => null
        };
        return TryNormalize(text, out var keys) ? keys : Default;
    }

    /// <summary>Copies the settings dictionary for undo and removes the setting on reset to default.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene, string keys)
    {
        if (!TryNormalize(keys, out var valid)) throw new ArgumentException("Invalid movement bindings.", nameof(keys));
        if (valid == Default && scene.Settings?.ContainsKey(SettingsKey) != true) return scene;
        if (valid != Default && Read(scene) == valid) return scene;
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (valid == Default) settings.Remove(SettingsKey);
        else settings[SettingsKey] = valid;
        return scene with { Settings = settings };
    }

    /// <summary>Translates a movement slot into its actual USB HID keyboard usage.</summary>
    internal static ushort HidUsage(string keys, int index) => index switch
    {
        >= 0 and < 4 => (ushort)(4 + keys[index] - 'A'),
        4 => 0x52, // Up
        5 => 0x50, // Left
        6 => 0x51, // Down
        7 => 0x4F, // Right
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    /// <summary>Finds the primary physical key, or a permanent arrow alternative.
    /// Logical letters are used only when the platform did not supply a physical key.</summary>
    internal static int FindSlot(string keys, PhysicalKey physical, Key logical)
    {
        var arrow = logical switch { Key.Up => 4, Key.Left => 5, Key.Down => 6, Key.Right => 7, _ => -1 };
        if (arrow >= 0) return arrow;
        var name = physical == default ? logical.ToString() : physical.ToString();
        return name.Length == 1 ? keys.IndexOf(name[0]) : -1;
    }
}

public partial class MainWindow
{
    /// <summary>Reflects active scene settings and disables controls outside an open scene.</summary>
    private void RefreshMovementKeys()
    {
        MovementKeysInput.Text = SceneMovementKeys.Read(_currentScene);
        MovementKeysInput.IsEnabled = ApplyMovementKeys.IsEnabled = ResetMovementKeys.IsEnabled = _currentScene is not null;
    }

    /// <summary>Validates or resets bindings as one undoable scene-local edit.</summary>
    private void OnMovementKeysClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is null || _dragEntityId.HasValue) return;
        var requested = sender == ResetMovementKeys ? SceneMovementKeys.Default : MovementKeysInput.Text;
        if (!SceneMovementKeys.TryNormalize(requested, out var keys))
        {
            SetStatus(EditorLocalization.Get("MovementKeysError"));
            MovementKeysInput.Focus();
            MovementKeysInput.SelectAll();
            return;
        }
        // Reset also removes a malformed persisted value, even if its effective fallback was WASD.
        var next = SceneMovementKeys.Write(_currentScene, keys);
        if (!ReferenceEquals(next, _currentScene))
        {
            RememberScene();
            _currentScene = next;
            SetStatus(EditorLocalization.Get("PlayerUpdated"));
        }
        RefreshMovementKeys();
    }
}
