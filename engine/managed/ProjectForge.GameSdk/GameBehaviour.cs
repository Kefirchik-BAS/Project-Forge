using System.Collections.Frozen;

namespace ProjectForge.GameSdk;

/// <summary>Explicit opt-in endpoint for a typed integer signal from a committed visual graph event.
/// Only the owning host may invoke an already bound trusted behaviour; no reflection or source loading.</summary>
public interface IGraphIntSignalReceiver
{
    /// <summary>Handle an allowlisted signal; return false for unsupported or unavailable action.</summary>
    bool ReceiveGraphIntSignal(string signal,int value);
}

/// <summary>Base class for a single entity-bound game behaviour. Override only needed callbacks.</summary>
public abstract class GameBehaviour
{
    private bool _bound;
    private FrozenDictionary<string, int>? _authoringParameters;

    /// <summary>Read an immutable per-object Int32 input from the saved scene. Missing inputs return false, never a global variable.</summary>
    protected bool TryReadIntParameter(string name, out int value)
    {
        value = 0;
        return Entity.IsValid && _authoringParameters is not null && name is not null &&
            _authoringParameters.TryGetValue(name, out value);
    }

    /// <summary>Entity supplied by the owning runtime; never a native pointer.</summary>
    public Entity Entity { get; private set; }

    /// <summary>Resolves stable entity references inside this behaviour's own runtime world.</summary>
    protected IWorld World => Entity.GetWorld();

    /// <summary>Queue one Int32 event from this active callback; only successful callbacks publish, never reentrantly.</summary>
    protected bool TryEmitGraphIntEvent(string name,int value) => Entity.TryEmitGraphIntEvent(this,name,value);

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

    /// <summary>Runs after a completed fixed tick when a new solid solver pair is observed; sensors are excluded.</summary>
    protected virtual void OnSolidContactBegin(Entity other) { }

    /// <summary>Runs when a previously observed solid solver pair disappears. The old handle may now be stale.</summary>
    protected virtual void OnSolidContactEnd(Entity other) { }

    /// <summary>Runs on a native sensor when a non-sensor visitor is first observed after a fixed tick.</summary>
    protected virtual void OnSensorEnter(Entity visitor) { }

    /// <summary>Runs when a previously observed visitor leaves or is destroyed; its old handle may be stale.</summary>
    protected virtual void OnSensorExit(Entity visitor) { }

    /// <summary>Runs when the behaviour leaves the enabled state.</summary>
    protected virtual void OnDisable() { }

    /// <summary>Runs once at the end of the binding lifetime, including disabled behaviours.</summary>
    protected virtual void OnDestroy() { }

    /// <summary>Bind once to a validated runtime identity; only the managed host can call this.</summary>
    internal void Bind(Entity entity, IReadOnlyDictionary<string, int>? authoringParameters = null)
    {
        if (_bound) throw new InvalidOperationException("A behaviour instance can only be bound once.");
        if (!entity.IsValid) throw new ArgumentException("Expected a live entity.");
        if (authoringParameters is { Count: > 0 })
        {
            if (authoringParameters.Count > 16 || authoringParameters.Keys.Any(name => name is not { Length: > 0 and <= 48 } ||
                !(char.IsAsciiLetter(name[0]) || name[0] == '_') || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')))
                throw new ArgumentException("Invalid behaviour authoring parameters.");
            _authoringParameters = authoringParameters.ToFrozenDictionary(StringComparer.Ordinal);
        }
        Entity = entity;
        _bound = true;
    }

    internal void Create() => OnCreate();
    internal void Enable() => OnEnable();
    internal void Start() => OnStart();
    internal void Update(float deltaSeconds) => OnUpdate(deltaSeconds);
    internal void FixedUpdate(float deltaSeconds) => OnFixedUpdate(deltaSeconds);
    internal void SolidContactBegin(Entity other) => OnSolidContactBegin(other);
    internal void SolidContactEnd(Entity other) => OnSolidContactEnd(other);

    internal void SensorEnter(Entity visitor) => OnSensorEnter(visitor);
    internal void SensorExit(Entity visitor) => OnSensorExit(visitor);

    /// <summary>Detect actual overrides once when binding; ordinary behaviours never poll physics.</summary>
    internal bool HasSolidContactCallbacks => Overrides(nameof(OnSolidContactBegin)) || Overrides(nameof(OnSolidContactEnd));

    /// <summary>Opt in independently to sensor callbacks, including inherited overrides.</summary>
    internal bool HasSensorCallbacks => Overrides(nameof(OnSensorEnter)) || Overrides(nameof(OnSensorExit));

    /// <summary>Rejects unrelated method hiding; only a genuine virtual override opts into snapshots.</summary>
    private bool Overrides(string name)
    {
        var method = GetType().GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            binder: null, types: [typeof(Entity)], modifiers: null);
        return method is not null && method.DeclaringType != typeof(GameBehaviour) &&
            method.GetBaseDefinition().DeclaringType == typeof(GameBehaviour);
    }

    internal void Disable() => OnDisable();
    internal void Destroy()
    {
        try { OnDestroy(); }
        finally { _authoringParameters = null; }
    }
}
