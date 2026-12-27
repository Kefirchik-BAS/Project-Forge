namespace ProjectForge.GameSdk;

/// <summary>Direction of an explicitly registered, integer-only C# endpoint.</summary>
public enum GraphIntEndpointDirection
{
    /// <summary>A completed visual event invokes a trusted C# receiver.</summary>
    Command,
    /// <summary>A successful C# callback queues a value for a later visual event.</summary>
    Event
}

/// <summary>Immutable authored behaviour endpoint; label key belongs to the editor localization catalogue.</summary>
public readonly record struct GraphIntEndpointDescriptor(string BehaviourMode,string Id,GraphIntEndpointDirection Direction,string LabelKey);

/// <summary>Trusted endpoint declarations shared by the graph compiler, editor, SDK and runtime. No method discovery or code loading.</summary>
public static class GraphIntEndpointCatalog
{
    /// <summary>Stable authored session-driven rotation mode.</summary>
    public const string SessionRotation="session_rotate";
    /// <summary>Explicitly selected standard user C# bridge, not a reflected method name.</summary>
    public const string UserBridge="user_int_bridge";
    /// <summary>Deliver a signed Int32 directly to the target user's opted-in behaviour.</summary>
    public const string UserCommand="user.set_value";
    /// <summary>Report an Int32 from an actual successful user callback, by entity identity.</summary>
    public const string UserEvent="user.value_changed";
    /// <summary>Normalize and set the current rotation angle.</summary>
    public const string RotationSetAngle="rotation.set_angle";
    /// <summary>Store a clamped speed for the next physical sample.</summary>
    public const string RotationSetSpeed="rotation.set_speed";
    /// <summary>Confirmation of a successfully set native angle.</summary>
    public const string RotationAngleSet="rotation.angle_set";
    /// <summary>Effective speed changed in a successful fixed update.</summary>
    public const string RotationSpeedChanged="rotation.speed_changed";

    private static readonly GraphIntEndpointDescriptor[] Entries=
    [
        new(SessionRotation,RotationSetAngle,GraphIntEndpointDirection.Command,"GraphSignalAngle"),
        new(SessionRotation,RotationSetSpeed,GraphIntEndpointDirection.Command,"GraphSignalSpeed"),
        new(SessionRotation,RotationAngleSet,GraphIntEndpointDirection.Event,"GraphEventAngleSet"),
        new(SessionRotation,RotationSpeedChanged,GraphIntEndpointDirection.Event,"GraphEventSpeedChanged"),
        new(UserBridge,UserCommand,GraphIntEndpointDirection.Command,"GraphUserIntCommand"),
        new(UserBridge,UserEvent,GraphIntEndpointDirection.Event,"GraphUserIntEvent")
    ];

    /// <summary>Copy declarations for one exact authored behaviour and direction, in stable picker order.</summary>
    public static GraphIntEndpointDescriptor[] ForBehaviour(string mode,GraphIntEndpointDirection direction)
        =>Entries.Where(e=>e.BehaviourMode==mode&&e.Direction==direction).ToArray();

    /// <summary>True when the registry exposes at least one typed endpoint for this exact mode.</summary>
    public static bool HasEndpoints(string mode)
        =>Entries.Any(e=>e.BehaviourMode==mode);

    /// <summary>Check an exact known name/direction without accepting reflection, prefixes or arbitrary method names.</summary>
    public static bool IsKnown(string? id,GraphIntEndpointDirection direction)
        =>Describe(id,direction).HasValue;

    /// <summary>Validate both identity and direction against a specific authored behaviour.</summary>
    public static bool Supports(string mode,string? id,GraphIntEndpointDirection direction)
    {
        foreach(var entry in Entries)if(entry.BehaviourMode==mode&&entry.Id==id&&entry.Direction==direction)return true;
        return false;
    }

    /// <summary>Return the display label declaration without exposing the mutable registry.</summary>
    public static GraphIntEndpointDescriptor? Describe(string? id,GraphIntEndpointDirection direction)
    {
        foreach(var entry in Entries)if(entry.Id==id&&entry.Direction==direction)return entry;
        return null;
    }
}
