namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid, PointLight2D> _pointLights = new();
    private readonly HashSet<Guid> _lightOnlyEntities = new();
    private readonly Dictionary<Guid, ShadowBox2D> _shadowBoxes = new();
    internal int AmbientLight { get; private set; } = 100;

    /// <summary>Capture one current light catalog by stable entity UUID, including hidden sources and the actual ambient value.</summary>
    internal RuntimeLightingSnapshot CaptureLightingComparison()
    {
        var snapshots=CaptureSnapshot();
        var values=snapshots.Where(e=>_pointLights.ContainsKey(e.Id))
            .ToDictionary(e=>e.Id,e=>new RuntimeLightValue(_pointLights[e.Id],e.Visible));
        return new(AmbientLight,values);
    }

    /// <summary>Registers enabled authored lights independently of the ECS graphics and physics components.</summary>
    private void InitializeLight(ForgeSceneEntity entity)
    {
        var light = SceneLighting2D.Read(entity);
        var shadow = SceneShadow2D.Read(entity);
        if (light is { } settings)
        {
            if (_pointLights.Count >= SceneLighting2D.Limit) throw new InvalidDataException(EditorLocalization.Get("LightLimit"));
            _pointLights.Add(entity.Id, settings);
        }
        if (shadow is { } box)
        {
            if (_shadowBoxes.Count >= SceneShadow2D.Limit) throw new InvalidDataException(EditorLocalization.Get("ShadowLimit"));
            _shadowBoxes.Add(entity.Id, box);
        }
        if ((light.HasValue || shadow.HasValue) &&
            entity.Components.All(c => c.TypeId is "forge.transform2d" or SceneParticleEmitter.TypeId or SceneLighting2D.TypeId or SceneShadow2D.TypeId))
            _lightOnlyEntities.Add(entity.Id);
    }

    /// <summary>Derives current world rectangles; hidden, disabled and consumed objects no longer block lights.</summary>
    internal ShadowCaster2D[] CaptureShadowCasters(IEnumerable<RuntimeEntitySnapshot> snapshots,
        Func<RuntimeEntitySnapshot,ShadowBox2D,ShadowCaster2D?>? resolve=null)
    {
        if(_shadowBoxes.Count==0)return [];
        if(resolve is null)return snapshots.Where(item=>item.Visible&&_shadowBoxes.ContainsKey(item.Id))
            .Select(item=>_shadowBoxes[item.Id].ToWorld(item.Transform)).ToArray();
        var result=new List<ShadowCaster2D>();
        foreach(var item in snapshots)
            if(item.Visible&&_shadowBoxes.TryGetValue(item.Id,out var box)&&resolve(item,box) is {} caster)
                result.Add(caster);
        return result.ToArray();
    }

    /// <summary>Uses the live ECS snapshot already captured for this rendered frame; hidden and consumed sources are omitted.</summary>
    internal LightSource2D[] CaptureLights(IEnumerable<RuntimeEntitySnapshot> snapshots) =>
        _pointLights.Count == 0 ? [] : snapshots.Where(item => item.Visible && _pointLights.ContainsKey(item.Id))
            .Select(item =>
            {
                var settings = _pointLights[item.Id];
                // An omnidirectional light must not invalidate its raster when the object rotates.
                return new LightSource2D(item.Transform.PositionX, item.Transform.PositionY, settings,
                    settings.ConeDegrees == 360 ? 0 : item.Transform.RotationDegrees);
            })
            .ToArray();
}
