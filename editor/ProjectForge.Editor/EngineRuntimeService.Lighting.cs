namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid, PointLight2D> _pointLights = new();
    private readonly HashSet<Guid> _lightOnlyEntities = new();
    internal int AmbientLight { get; private set; } = 100;

    /// <summary>Registers enabled authored lights independently of the ECS graphics and physics components.</summary>
    private void InitializeLight(ForgeSceneEntity entity)
    {
        if (SceneLighting2D.Read(entity) is not { } settings) return;
        if (_pointLights.Count >= SceneLighting2D.Limit) throw new InvalidDataException(EditorLocalization.Get("LightLimit"));
        _pointLights.Add(entity.Id, settings);
        if (entity.Components.All(c => c.TypeId is "forge.transform2d" or SceneParticleEmitter.TypeId or SceneLighting2D.TypeId))
            _lightOnlyEntities.Add(entity.Id);
    }

    /// <summary>Uses the live ECS snapshot already captured for this rendered frame; hidden and consumed sources are omitted.</summary>
    internal LightSource2D[] CaptureLights(IEnumerable<RuntimeEntitySnapshot> snapshots) =>
        snapshots.Where(item => item.Visible && _pointLights.ContainsKey(item.Id))
            .Select(item => new LightSource2D(item.Transform.PositionX, item.Transform.PositionY, _pointLights[item.Id]))
            .ToArray();
}
