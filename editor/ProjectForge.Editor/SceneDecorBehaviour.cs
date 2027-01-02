using System.Text.Json;
using ProjectForge.GameSdk;
using ProjectForge.ManagedRuntime;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Versioned allowlist of built-in decoration behaviours; no paths or external code.</summary>
internal readonly record struct SceneDecorBehaviour(string Mode, double Rate, double Amplitude, int TargetCellX=0,int TargetCellY=0,int Padding=8,bool RoundTrip=false,string SpeedKey="",string AngleKey="",double ApproachSpeed=0,double DetectionRadius=0,double StopDistance=0,string ActivationKey="",string StateKey="",string Route="",bool RoutePingPong=false,bool NavigateTiles=false)
{
    internal const string TypeId = "forge.decor_behaviour2d";
    internal bool IsValid => (Mode=="tile_route"||TargetCellX==0&&TargetCellY==0&&Padding==8&&!RoundTrip) && (Mode=="session_rotate"||SpeedKey==""&&AngleKey=="") && (Mode=="encounter"||ApproachSpeed==0&&DetectionRadius==0&&StopDistance==0&&ActivationKey==""&&StateKey==""&&Route==""&&!RoutePingPong&&!NavigateTiles) && (Mode switch
    {
        "encounter" => double.IsFinite(Rate)&&Rate is >=1 and <=1000&&double.IsFinite(Amplitude)&&Amplitude is >=1 and <=500&&
            double.IsFinite(ApproachSpeed)&&ApproachSpeed is >=1 and <=1000&&double.IsFinite(DetectionRadius)&&DetectionRadius is >=1 and <=500&&
            double.IsFinite(StopDistance)&&StopDistance>=0&&StopDistance<DetectionRadius&&
            (ActivationKey==""||GraphNodeTypes.IsSessionWatchKey(ActivationKey))&&(StateKey==""||GraphNodeTypes.IsSessionWatchKey(StateKey))&&
            (StateKey==""||StateKey!=ActivationKey)&&EncounterPatrolRoute.TryParse(Route,out _)&&(Route.Length!=0||!RoutePingPong),
        "session_rotate" => Rate==0 && Amplitude==0 && GraphSessionState.IsValidKey(SpeedKey) &&
            GraphSessionState.IsValidKey(AngleKey) && !string.Equals(SpeedKey,AngleKey,StringComparison.Ordinal),
        "rotate" => double.IsFinite(Rate) && Math.Abs(Rate) <= 720 && Amplitude == 0,
        "orbit" => double.IsFinite(Rate) && Math.Abs(Rate) <= 720 && double.IsFinite(Amplitude) && Amplitude is >= 1 and <= 500,
        "patrol" or "chase" => double.IsFinite(Rate) && Rate is >= 1 and <= 1000 && double.IsFinite(Amplitude) && Amplitude is >= 1 and <= 500,
        "input_move" => double.IsFinite(Rate) && Rate is >= 1 and <= 1000 && Amplitude == 0,
        "tile_route" => double.IsFinite(Rate) && Rate is >=1 and <=1000 && Amplitude==0 &&
            SceneTileMap.ValidCell(SceneTileMap.MinCellSize,TargetCellX,TargetCellY) && Padding is >=0 and <=16,
        "bob" => double.IsFinite(Rate) && Rate is >= .1 and <= 5 && double.IsFinite(Amplitude) && Amplitude is >= 1 and <= 500,
        _ => false
    });

    /// <summary>Validates authored or deserialized data before a known behaviour is instantiated.</summary>
    internal static SceneDecorBehaviour? Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(c => c.TypeId == TypeId);
        if (component is null) return null;
        if (component.SchemaVersion is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9) || component.Data.Count != (component.SchemaVersion==5?7:component.SchemaVersion==6?5:component.SchemaVersion==9?11:component.SchemaVersion==8?10:component.SchemaVersion==7?8:3) ||
            !component.Data.TryGetValue("mode", out var raw) ||
            !component.Data.TryGetValue("rate", out var rate) ||
            !component.Data.TryGetValue("amplitude", out var amplitude))
            throw new InvalidDataException("Invalid decoration behaviour fields.");
        string? mode = raw switch
        {
            string value => value,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
        var settings = new SceneDecorBehaviour(mode ?? "", Number(rate), Number(amplitude));
        if(component.SchemaVersion==5)
        {
            if(!component.Data.TryGetValue("target_cell_x",out var x)||!component.Data.TryGetValue("target_cell_y",out var y)||
                !component.Data.TryGetValue("padding_cells",out var padding)||!component.Data.TryGetValue("round_trip",out var repeat)||
                !TryInteger(x,out int cx)||!TryInteger(y,out int cy)||!TryInteger(padding,out int cells)||!TryBoolean(repeat,out bool roundTrip))
                throw new InvalidDataException("Invalid tile route behaviour fields.");
            settings=settings with{TargetCellX=cx,TargetCellY=cy,Padding=cells,RoundTrip=roundTrip};
        }

        if (component.SchemaVersion==6)
        {
            if (!component.Data.TryGetValue("speed_key",out var speed) ||
                !component.Data.TryGetValue("angle_key",out var angle) ||
                ReadString(speed) is not string speedKey || ReadString(angle) is not string angleKey)
                throw new InvalidDataException("Invalid session rotation fields.");
            settings=settings with {SpeedKey=speedKey,AngleKey=angleKey};
        }

        if(component.SchemaVersion is 7 or 8 or 9)
        {
            if(!component.Data.TryGetValue("approach_speed",out var speed)||!component.Data.TryGetValue("detection_radius",out var radius)||
                !component.Data.TryGetValue("stop_distance",out var stop)||!component.Data.TryGetValue("activation_key",out var activation)||
                !component.Data.TryGetValue("state_key",out var state)||ReadString(activation) is not string activationKey||ReadString(state) is not string stateKey)
                throw new InvalidDataException("Invalid encounter behaviour fields.");
            settings=settings with{ApproachSpeed=Number(speed),DetectionRadius=Number(radius),StopDistance=Number(stop),ActivationKey=activationKey,StateKey=stateKey};
        }

        if(component.SchemaVersion is 8 or 9)
        {
            if(!component.Data.TryGetValue("route_points",out var route)||!component.Data.TryGetValue("route_ping_pong",out var ping)||
                !TryBoolean(ping,out bool pingPong))throw new InvalidDataException("Invalid encounter patrol fields.");
            settings=settings with{Route=component.SchemaVersion==9&&route is JsonElement {ValueKind:JsonValueKind.Array} arr&&arr.GetArrayLength()==0
                ?"":EncounterPatrolRoute.ReadJson(route),RoutePingPong=pingPong};
            if(component.SchemaVersion==9)
            {
                if(!component.Data.TryGetValue("navigate_tiles",out var navigate)||!TryBoolean(navigate,out bool enabled)||!enabled)
                    throw new InvalidDataException("Invalid encounter navigation settings.");
                settings=settings with{NavigateTiles=true};
            }
        }

        if (!settings.IsValid || component.SchemaVersion != settings.Version) throw new InvalidDataException("Invalid decoration behaviour settings.");
        return settings;
    }

    /// <summary>Only the newly introduced modes use independent schema versions.</summary>
    private int Version => Mode switch { "encounter" => NavigateTiles?9:Route.Length==0?7:8, "session_rotate" => 6, "orbit" => 2, "input_move" => 3, "patrol" or "chase" => 4, "tile_route" => 5, _ => 1 };

    /// <summary>Reads an exact literal string from authored data or JSON, never coerces numbers.</summary>
    private static string? ReadString(object? raw) => raw switch
    {
        string value => value,
        JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
        _ => null
    };

    /// <summary>Reads strictly numeric fields from authored data or JSON, never strings.</summary>
    private static double Number(object? raw) => raw switch
    {
        double value => value,
        float value => value,
        int value => value,
        long value => value,
        JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetDouble(out var value) => value,
        _ => double.NaN
    };

    /// <summary>Only integral numeric values are accepted for signed cell coordinates and padding.</summary>
    private static bool TryInteger(object? raw,out int value)
    {double number=Number(raw);value=0;if(!double.IsFinite(number)||number<int.MinValue||number>int.MaxValue||Math.Truncate(number)!=number)return false;value=(int)number;return true;}

    /// <summary>Round-trip mode is a real boolean; strings and numbers are rejected.</summary>
    private static bool TryBoolean(object? raw,out bool value)
    {
        value=false;
        if(raw is bool flag){value=flag;return true;}
        if(raw is JsonElement {ValueKind:JsonValueKind.True or JsonValueKind.False} json){value=json.GetBoolean();return true;}
        return false;
    }

    /// <summary>Copies the component list, preserving undo snapshots and other components.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        if (!IsValid) throw new ArgumentException("Invalid decoration behaviour.");
        var component = new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = Version,
            Data = new() { ["mode"] = Mode, ["rate"] = Rate, ["amplitude"] = Amplitude } };
        if(Mode=="tile_route")
        {
            component.Data["target_cell_x"]=TargetCellX;component.Data["target_cell_y"]=TargetCellY;
            component.Data["padding_cells"]=Padding;component.Data["round_trip"]=RoundTrip;
        }
        if (Mode=="session_rotate")
        {
            component.Data["speed_key"]=SpeedKey;
            component.Data["angle_key"]=AngleKey;
        }
        if(Mode=="encounter")
        {
            component.Data["approach_speed"]=ApproachSpeed;component.Data["detection_radius"]=DetectionRadius;component.Data["stop_distance"]=StopDistance;
            component.Data["activation_key"]=ActivationKey;component.Data["state_key"]=StateKey;
            if(Route.Length!=0||NavigateTiles)
            {
                component.Data["route_points"]=Route.Length==0?JsonSerializer.SerializeToElement(Array.Empty<object>()):EncounterPatrolRoute.WriteJson(Route);
                component.Data["route_ping_pong"]=RoutePingPong;
                if(NavigateTiles)component.Data["navigate_tiles"]=true;
            }
        }
        return entity with { Components = entity.Components.Where(c => c.TypeId != TypeId).Append(component).ToArray() };
    }

    /// <summary>Removes the authored behaviour without changing transform or other data.</summary>
    internal static ForgeSceneEntity Remove(ForgeSceneEntity entity) =>
        entity with { Components = entity.Components.Where(c => c.TypeId != TypeId).ToArray() };

    private EncounterPatrolPoint[]? PatrolPoints()=>EncounterPatrolRoute.TryParse(Route,out var points)&&points.Length>0?points:null;

    /// <summary>Creates only an explicitly allowed engine-provided behaviour.</summary>
    internal GameBehaviour? Create(Guid? center,int cellSize=32) => Mode switch
    {
        "encounter" when IsValid => center is Guid actor&&actor!=Guid.Empty?new EncounterDecoration(new EntityId(actor),Rate,Amplitude,ApproachSpeed,DetectionRadius,StopDistance,ActivationKey,StateKey,PatrolPoints(),RoutePingPong,NavigateTiles?cellSize:0):null,
        "session_rotate" when IsValid => new SessionRotateDecoration(SpeedKey,AngleKey),
        "tile_route" when IsValid => new TileRouteDecoration(new(TargetCellX,TargetCellY),cellSize,Padding,Rate,RoundTrip),
        "patrol" when IsValid => new PatrolDecoration(Rate, Amplitude),
        "chase" when IsValid => center is Guid player && player != Guid.Empty ? new ChaseDecoration(new EntityId(player), Rate, Amplitude) : null,
        "rotate" when IsValid => new RotateDecoration(Rate),
        "input_move" when IsValid => new MoveDecoration(Rate),
        "bob" when IsValid => new BobDecoration(Rate, Amplitude),
        "orbit" when IsValid => center is Guid target && target != Guid.Empty ? new OrbitDecoration(new EntityId(target), Rate, Amplitude) : null,
        _ => throw new InvalidOperationException("Unsupported decoration behaviour.")
    };
}
