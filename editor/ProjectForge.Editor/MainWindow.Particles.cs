using Avalonia.Interactivity;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Shows the reusable particle source independently from sprite and collision settings.</summary>
    private void RefreshParticleEmitter(ForgeSceneEntity? entity)
    {
        var settings = entity is null ? null : SceneParticleEmitter.Read(entity);
        ParticleEmitterText.Text = settings is { } value
            ? EditorLocalization.Format("ParticleSummary", value.Rate, value.LifetimeTicks, value.Size, value.FinalSize)
            : EditorLocalization.Get("ParticleNone");
        EditParticleEmitter.IsEnabled = entity is not null;
        RemoveParticleEmitter.IsEnabled = settings.HasValue;
    }

    /// <summary>One reversible component edit from the inspector, with a stale-selection and scene-budget guard.</summary>
    private async void OnParticleEmitterClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            _groupSelection.Length > 1 || ProtectedSelection()) return;
        var entity = scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        if (entity is null) return;
        var before = SceneParticleEmitter.Read(entity);
        ParticleEmitterSettings? next = null;
        if (sender != RemoveParticleEmitter)
        {
            var dialog = new ParticleEmitterWindow(before ?? ParticleEmitterSettings.Default);
            next = await dialog.ShowDialog<ParticleEmitterSettings?>(this);
            if (!next.HasValue) return;
        }
        if (before == next || !ReferenceEquals(scene, _currentScene) || _selectedEntityId != entity.Id ||
            _switching || _saving || _confirming || ProtectedSelection()) return;
        var updated = scene.Entities.Select(e => e.Id == entity.Id ? SceneParticleEmitter.Write(e, next) : e).ToArray();
        try { SceneParticleEmitter.ValidateScene(updated); }
        catch (InvalidDataException error) { SetStatus(error.Message); return; }
        RememberScene();
        _currentScene = scene with { Entities = updated };
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get(next.HasValue ? "ParticleUpdated" : "ParticleRemoved"));
    }
}
