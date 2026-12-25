namespace ProjectForge.GameSdk;

/// <summary>Base class for a single entity-bound game behaviour. Override only needed callbacks.</summary>
public abstract class GameBehaviour
{
    private bool _bound;

    /// <summary>Entity supplied by the owning runtime; never a native pointer.</summary>
    public Entity Entity { get; private set; }

    /// <summary>Resolves stable entity references inside this behaviour's own runtime world.</summary>
    protected IWorld World => Entity.GetWorld();

    /// <summary>Runs once after binding, before enable or simulation.</summary>
    protected virtual void OnCreate() { }

    /// <summary>Runs each time the behaviour becomes enabled.</summary>
    protected virtual void OnEnable() { }

    /// <summary>Runs once before the first enabled variable or fixed update.</summary>
    protected virtual void OnStart() { }

    /// <summary>Runs once per enabled variable simulation update.</summary>
    protected virtual void OnUpdate(float deltaSeconds) { }

    /// <summary>Runs once per enabled fixed simulation step.</summary>
    protected virtual void OnFixedUpdate(float fixedDeltaSeconds) { }

    /// <summary>Runs when the behaviour leaves the enabled state.</summary>
    protected virtual void OnDisable() { }

    /// <summary>Runs once at the end of the binding lifetime, including disabled behaviours.</summary>
    protected virtual void OnDestroy() { }

    /// <summary>Bind once to a validated runtime identity; only the managed host can call this.</summary>
    internal void Bind(Entity entity)
    {
        if (_bound) throw new InvalidOperationException("A behaviour instance can only be bound once.");
        if (!entity.IsValid) throw new ArgumentException("Expected a live entity.");
        Entity = entity;
        _bound = true;
    }

    internal void Create() => OnCreate();
    internal void Enable() => OnEnable();
    internal void Start() => OnStart();
    internal void Update(float deltaSeconds) => OnUpdate(deltaSeconds);
    internal void FixedUpdate(float deltaSeconds) => OnFixedUpdate(deltaSeconds);
    internal void Disable() => OnDisable();
    internal void Destroy() => OnDestroy();
}
