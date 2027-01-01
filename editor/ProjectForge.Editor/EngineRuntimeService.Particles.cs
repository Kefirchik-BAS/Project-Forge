using ProjectForge.Gameplay;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly ParticleSimulation _particles = new();
    private readonly Dictionary<Guid, ulong> _particleHandles = new();
    private readonly HashSet<Guid> _particleOnlyEntities = new();

    internal int ParticleCount => _particles.Count;

    /// <summary>Registers only enabled, native-backed sources; particle visuals are not ECS entities.</summary>
    private void InitializeParticles(ForgeSceneEntity entity, ulong handle)
    {
        if (SceneParticleEmitter.Read(entity) is not { } settings) return;
        _particles.Add(entity.Id, settings);
        _particleHandles.Add(entity.Id, handle);
        if (entity.Components.All(c => c.TypeId is "forge.transform2d" or SceneParticleEmitter.TypeId or SceneLighting2D.TypeId or SceneShadow2D.TypeId))
            _particleOnlyEntities.Add(entity.Id);
    }

    /// <summary>Emitter-only objects have no artificial sprite in the game; their editor marker remains available.</summary>
    internal bool ShouldDrawRuntimeSprite(RuntimeEntitySnapshot entity) =>
        entity.Visible && (entity.SpriteAssetPath is not null || (!_particleOnlyEntities.Contains(entity.Id) && !_lightOnlyEntities.Contains(entity.Id) && !_triggerZoneOnlyEntities.Contains(entity.Id)));

    /// <summary>Reads the current world pose, once per emitter and executed fixed tick, without querying sprite data.</summary>
    private ParticleOrigin? ReadParticleOrigin(Guid id)
    {
        if (_hiddenVisuals.Contains(id) || IsConsumedPickup(id) || !_particleHandles.TryGetValue(id, out var handle))
            return null;
        var pose = new ForgeAbiTransform2D { StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>() };
        return ForgeNative.GetEntityTransform2D(_engine, _world, handle, ref pose) == 0
            ? new ParticleOrigin(pose.PositionX, pose.PositionY, pose.RotationDegrees) : null;
    }

    /// <summary>Advance the cosmetic world simulation only for native-executed ticks, never during camera/render updates.</summary>
    private void AdvanceParticles(uint steps)
    {
        for (uint tick = 0; tick < steps && _particleHandles.Count > 0; tick++) _particles.Advance(ReadParticleOrigin);
    }

    /// <summary>Snapshot for both render paths, isolated from the checkpoint and native ECS state.</summary>
    internal ParticleSnapshot[] CaptureParticles() => _particles.Capture();

    /// <summary>Copy live render samples into a preview-owned buffer, preserving immutable ordinary captures.</summary>
    internal int CopyParticleSnapshotTo(Span<ParticleSnapshot> destination) => _particles.CopySnapshotTo(destination);
}
