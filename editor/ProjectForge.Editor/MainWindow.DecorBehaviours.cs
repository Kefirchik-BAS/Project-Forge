using System.Globalization;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Synchronizes the selected object's decoration controls, including read-only conflicts.</summary>
    private void RefreshDecorBehaviour(ForgeSceneEntity? entity)
    {
        var settings = entity is null ? null : SceneDecorBehaviour.Read(entity);
        bool eligible = entity is not null && SceneBox2D.Read(entity) is null && ScenePlayer.Read(_currentScene).Id != entity.Id;
        DecorMode.SelectedIndex = settings?.Mode switch { "bob" => 1, "orbit" => 2, "input_move" => 3, "patrol" => 4, "chase" => 5, _ => 0 };
        if (settings is { Mode: "patrol" or "chase" } npc)
        {
            DecorMovementSpeed.Text = npc.Rate.ToString("G", CultureInfo.CurrentCulture);
            DecorRadius.Text = npc.Amplitude.ToString("G", CultureInfo.CurrentCulture);
        }
        DecorRotation.Text = (settings is { Mode: "rotate" or "orbit" } rotate ? rotate.Rate : 90).ToString("G", CultureInfo.CurrentCulture);
        DecorFrequency.Text = (settings is { Mode: "bob" } bob ? bob.Rate : 1).ToString("G", CultureInfo.CurrentCulture);
        DecorAmplitude.Text = (settings is { Mode: "bob" } oscillation ? oscillation.Amplitude : 24).ToString("G", CultureInfo.CurrentCulture);
        DecorRadius.Text = (settings is { Mode: "orbit" } orbit ? orbit.Amplitude : 100).ToString("G", CultureInfo.CurrentCulture);
        DecorMovementSpeed.Text = (settings is { Mode: "input_move" } movement ? movement.Rate : 90).ToString("G", CultureInfo.CurrentCulture);
        if (settings is { Mode: "patrol" or "chase" } npcSettings)
        {
            DecorMovementSpeed.Text = npcSettings.Rate.ToString("G", CultureInfo.CurrentCulture);
            DecorRadius.Text = npcSettings.Amplitude.ToString("G", CultureInfo.CurrentCulture);
        }
        UpdateDecorFields();
        DecorMode.IsEnabled = DecorRotation.IsEnabled = DecorFrequency.IsEnabled = DecorAmplitude.IsEnabled = DecorRadius.IsEnabled = DecorMovementSpeed.IsEnabled = ApplyDecor.IsEnabled = eligible;
        ClearDecor.IsEnabled = settings.HasValue;
        DecorStatus.Text = EditorLocalization.Get(entity is null ? "DecorSelect" :
            !eligible ? "DecorBlocked" : (settings?.Mode is "orbit" or "input_move") && ScenePlayer.Read(_currentScene).Id is null ? "DecorRequiresPlayer" : settings.HasValue ? "DecorConfigured" : "DecorNone");
    }

    /// <summary>Only display parameters of the selected mode in the compact inspector.</summary>
    private void UpdateDecorFields()
    {
        bool bob = DecorMode.SelectedIndex == 1, orbit = DecorMode.SelectedIndex == 2, movement = DecorMode.SelectedIndex == 3;
        bool npc = DecorMode.SelectedIndex is 4 or 5;
        DecorRotationLabel.IsVisible = DecorRotation.IsVisible = !bob && !movement && !npc;
        DecorMovementSpeedLabel.IsVisible = DecorMovementSpeed.IsVisible = movement || npc;
        DecorFrequencyLabel.IsVisible = DecorFrequency.IsVisible = DecorAmplitudeLabel.IsVisible = DecorAmplitude.IsVisible = bob;
        DecorRadiusLabel.IsVisible = DecorRadius.IsVisible = orbit || npc;
    }

    /// <summary>Accepts a single localized decimal separator and rejects non-finite fields.</summary>
    private static bool TryDecorNumber(string? text, out double value) =>
        double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>Writes or removes the selected component as one undoable edit.</summary>
    private void OnDecorBehaviourClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving || ProtectedSelection())
            return;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null) return;
        var before = SceneDecorBehaviour.Read(entity);
        SceneDecorBehaviour? after;
        if (sender == ClearDecor)
        {
            if (!before.HasValue) return;
            after = null;
        }
        else
        {
            if (SceneBox2D.Read(entity) is not null || ScenePlayer.Read(scene).Id == entity.Id) return;
            if (DecorMode.SelectedIndex == 0 && TryDecorNumber(DecorRotation.Text, out var speed))
                after = new("rotate", speed, 0);
            else if (DecorMode.SelectedIndex == 1 && TryDecorNumber(DecorFrequency.Text, out var frequency) &&
                TryDecorNumber(DecorAmplitude.Text, out var amplitude))
                after = new("bob", frequency, amplitude);
            else if (DecorMode.SelectedIndex == 2 && TryDecorNumber(DecorRotation.Text, out var orbitSpeed) &&
                TryDecorNumber(DecorRadius.Text, out var radius))
                after = new("orbit", orbitSpeed, radius);
            else if (DecorMode.SelectedIndex == 3 && TryDecorNumber(DecorMovementSpeed.Text, out var movementSpeed))
                after = new("input_move", movementSpeed, 0);
            else if (DecorMode.SelectedIndex is 4 or 5 && TryDecorNumber(DecorMovementSpeed.Text, out var npcSpeed) &&
                TryDecorNumber(DecorRadius.Text, out var npcRange) && (DecorMode.SelectedIndex != 5 || ScenePlayer.Read(scene).Id.HasValue))
                after = new(DecorMode.SelectedIndex == 4 ? "patrol" : "chase", npcSpeed, npcRange);
            else after = null;
            if (after is not { IsValid: true }) { SetStatus(EditorLocalization.Get("DecorInvalid")); return; }
        }
        if (before == after) return;
        var updated = after is { } settings ? settings.Write(entity) : SceneDecorBehaviour.Remove(entity);
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item => item.Id == updated.Id ? updated : item).ToArray() };
        RefreshHierarchy(updated.Id);
        SetStatus(EditorLocalization.Get("DecorUpdated"));
    }
}
