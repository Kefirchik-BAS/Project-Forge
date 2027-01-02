using System.Text.Json;

using ProjectForge.GameSdk;

namespace ProjectForge.VisualLogic;

/// <summary>Stable error identifiers with source graph/node context for editor diagnostics.</summary>
public sealed class GraphDiagnosticException(string code, Guid graphId, Guid? nodeId, string detail)
    : Exception($"{code} · {graphId:D} · {nodeId?.ToString("D") ?? "-"} · {detail}")
{
    public string Code { get; } = code;
    public Guid GraphId { get; } = graphId;
    public Guid? NodeId { get; } = nodeId;
}

/// <summary>Built-in, permission-free node types available in IR version 1.</summary>
public static class GraphNodeTypes
{
    public const string Start = "forge.event.start";
    /// <summary>A named, scene-local receiver; its identity is the entry node UUID and its title is GraphEvent.Name.</summary>
    public const string UserEvent = "forge.event.user";
    /// <summary>Queue one exact receiver in the current bounded dispatch; no persisted queue or payload.</summary>
    public const string EmitUserEvent = "forge.flow.emit_user_event";
    public const int MaxUserEventNameLength = 64;
    public const int MaxUserEventEmissions = 64;
    /// <summary>Names are trimmed, printable, and bounded; uniqueness is checked per graph with OrdinalIgnoreCase.</summary>
    public static bool ValidUserEventName(string? name)
    {
        if(name is null||name.Length is <1 or >MaxUserEventNameLength||string.IsNullOrWhiteSpace(name)||name.Trim()!=name)return false;
        for(int i=0;i<name.Length;i++)
        {
            if(char.GetUnicodeCategory(name,i) is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator)return false;
            if(char.IsSurrogate(name[i]))
            {
                if(!char.IsSurrogatePair(name,i))return false;
                i++;
            }
        }
        return true;
    }
    public const string TriggerEnter = "forge.event.trigger_enter";
    public const string TriggerExit = "forge.event.trigger_exit";
    public const string ContactEnter = "forge.event.contact_enter";
    public const string ContactExit = "forge.event.contact_exit";
    public const string ContactEnter3D = "forge.event.contact_enter_3d";
    public const string ContactExit3D = "forge.event.contact_exit_3d";
    public const string SensorEnter3D = "forge.event.sensor_enter_3d";
    public const string SensorExit3D = "forge.event.sensor_exit_3d";
    /// <summary>Separate 3D trigger events are symmetric unlike directed 2D sensors.</summary>
    public static bool IsSensorEvent3D(string type) => type is SensorEnter3D or SensorExit3D;

    /// <summary>Separate 3D pair entries never resolve through 2D entity IDs.</summary>
    public static bool IsContactEvent3D(string type) => type is ContactEnter3D or ContactExit3D or SensorEnter3D or SensorExit3D;
    public const string SensorEnter = "forge.event.sensor_enter";
    public const string SensorExit = "forge.event.sensor_exit";

    /// <summary>Sensor events preserve the directed sensor/visitor identities, unlike solid pairs.</summary>
    public static bool IsSensorEvent(string type) => type is SensorEnter or SensorExit;

    /// <summary>All native solver pair events use the same flow port and dispatch budget.</summary>
    public static bool IsPairEvent(string type) => type is ContactEnter or ContactExit or SensorEnter or SensorExit;
    public const string Timer = "forge.event.timer";
    /// <summary>A public shared Int32 sampled at the fixed-tick boundary, not a synchronous write callback.</summary>
    public const string SessionIntChanged = "forge.event.session_int_changed";
    public static bool IsSessionWatchDirection(int direction) => direction is 0 or 1 or -1 or 3 or -3;
    public static bool IsSessionWatchCrossing(int direction) => direction is 3 or -3;
    public static bool IsSessionWatchKey(string? key) => GraphSessionState.IsValidKey(key) &&
        !key!.StartsWith("ForgePickup.",StringComparison.OrdinalIgnoreCase) && !IsPrivateDestructionKey(key);
    internal static bool IsPrivateDestructionKey(string? key) => key?.StartsWith("ForgeBreak.",StringComparison.OrdinalIgnoreCase)==true;
    /// <summary>Observe only the canonical UUID latch emitted by the scene host, never a case alias.</summary>
    public static bool TryGetDestructionEventTarget(string? key,out Guid target)
    {
        target=Guid.Empty;
        if(key is null||!key.StartsWith("ForgeBreak.",StringComparison.Ordinal)||
           !Guid.TryParseExact(key.AsSpan("ForgeBreak.".Length),"N",out var id)||id==Guid.Empty||
           key!="ForgeBreak."+id.ToString("N"))return false;
        target=id;return true;
    }
    public static bool IsDestructionEventKey(string? key)=>TryGetDestructionEventTarget(key,out _);
    public static bool IsSessionEventKey(string? key)=>IsSessionWatchKey(key)||IsDestructionEventKey(key);
    public const string KeyDown = "forge.event.key_down";
    public const string KeyUp = "forge.event.key_up";
    public const string UiClick = "forge.event.ui_click";
    public const string MovementStart = "forge.event.movement_start";
    public const string MovementStop = "forge.event.movement_stop";
    public const string AnimationCompleted = "forge.event.animation_completed";
    public const string AnimationMarker = "forge.event.animation_marker";
    public const string Message = "forge.flow.message";
    public const string MessageInt = "forge.flow.message_int";
    public const string ClearMessage = "forge.flow.clear_message";
    public const string SetInt = "forge.variable.set_int";
    public const string RandomInt = "forge.variable.random_int";
    public static bool ValidRandomBound(int bound)=>bound is >=1 and <=1_000_000;
    public const string AddInt = "forge.variable.add_int";
    public const string SubtractInt = "forge.variable.subtract_int";
    public const string MultiplyInt = "forge.variable.multiply_int";
    public const string DivideInt = "forge.variable.divide_int";
    public const string ModuloInt = "forge.variable.modulo_int";
    public const string BranchIntGe = "forge.flow.branch_int_ge";
    public const string BranchIntGt = "forge.flow.branch_int_gt";
    public const string BranchIntLe = "forge.flow.branch_int_le";
    public const string BranchIntLt = "forge.flow.branch_int_lt";
    public const string BranchIntEq = "forge.flow.branch_int_eq";
    public const string BranchIntNe = "forge.flow.branch_int_ne";
    /// <summary>Compare the committed world positions of two distinct 2D objects.</summary>
    public const string BranchDistance2D = "forge.transform2d.branch_distance";
    public static bool ValidDistance2D(int radius) => radius is >= 1 and <= 500;

    public const string BranchRay2D = "forge.physics2d.branch_ray";
    /// <summary>Read-only reachability through authored solid tile cells between live 2D entity positions.</summary>
    public const string BranchTileRoute2D = "forge.navigation2d.branch_tile_route";
    /// <summary>Read the shortest number of cell-to-cell steps into an Int32, or -1 for a completed miss.</summary>
    public const string ReadTileRouteLength2D = "forge.navigation2d.read_tile_route_length";
    /// <summary>Both navigation nodes use two live entity IDs and bounded padding.</summary>
    public static bool IsTileRoute2D(string type)=>type is BranchTileRoute2D or ReadTileRouteLength2D;

    /// <summary>Maximum extra search cells around the current endpoints.</summary>
    public static bool ValidTileRoutePadding(int padding) => padding is >=0 and <=16;

    public const string BranchGround3D = "forge.physics3d.branch_ground_support";
    /// <summary>Ground sweep distance in millimetres and minimum upward normal in percent.</summary>
    public static bool ValidGround3D(int distanceMm,int normalPercent,int mask) =>
        distanceMm is >=5 and <=2000 && normalPercent is >=5 and <=100 && ValidRay3DMask(mask);
    public const string BranchLastContact3D = "forge.physics3d.branch_last_step_contact";
    public const string BranchSensorContact3D = "forge.physics3d.branch_sensor_contact";
    public const string BranchPersistentContact3D = "forge.physics3d.branch_persistent_contact";
    /// <summary>Active, began or ended (ABI 1.26).</summary>
    public static bool ValidPersistentContactSet(int set)=>set is >=0 and <=2;
    public const string BranchRay3D = "forge.physics3d.branch_ray";
    public const string BranchSphere3D = "forge.physics3d.branch_sphere_overlap";
    public const string ReadSphereCount3D = "forge.physics3d.read_sphere_overlap_count";
    /// <summary>Both sphere nodes use the current 3D centre UUID, mask and radius in tenths of metres.</summary>
    public static bool IsSphere3D(string type) => type is BranchSphere3D or ReadSphereCount3D;
    /// <summary>Positive sphere radius of 0.1 to 100 metres.</summary>
    public static bool ValidSphere3DRadius(int tenths) => tenths is >=1 and <=1000;

    public const string BranchArea2D = "forge.physics2d.branch_area";
    public const string BranchJointLength2D = "forge.physics2d.branch_joint_length";
    public const string BranchBodySpeed2D = "forge.physics2d.branch_body_speed";
    public const string BranchLinearSpeed3D = "forge.physics3d.branch_linear_speed";
    public const string BranchAngularSpeed3D = "forge.physics3d.branch_angular_speed";
    public const string ReadLinearSpeed3D = "forge.physics3d.read_linear_speed_int";
    public const string ReadAngularSpeed3D = "forge.physics3d.read_angular_speed_int";

    /// <summary>Numeric read nodes write a rounded SI magnitude in tenths to an Int32 graph variable.</summary>
    public static bool IsSpeedRead3D(string type) => type is ReadLinearSpeed3D or ReadAngularSpeed3D;

    /// <summary>Two magnitude conditions read the current linear or angular solver speed.</summary>
    public static bool IsSpeed3D(string type) => type is BranchLinearSpeed3D or BranchAngularSpeed3D;
    /// <summary>Shared reference rules for dynamic-body commands and queries.</summary>
    public static bool IsDynamicBody3DNode(string type) => IsMotion3D(type) || IsSpeed3D(type) || IsSpeedRead3D(type);

    /// <summary>Positive tenths of SI magnitude; thresholds cover simultaneous bounded motion on all three axes.</summary>
    public static bool ValidSpeed3DThreshold(string type,int value) => (type is BranchLinearSpeed3D or BranchAngularSpeed3D) &&
        value >= 1 && value <= (type==BranchAngularSpeed3D ? 500 : 2000);
    /// <summary>Positive speed threshold in tenths of metres per second.</summary>
    public static bool ValidBodySpeedThreshold(int speed) => speed is >= 1 and <= 1000;
    public const string BreakJoint2D = "forge.physics2d.break_joint";
    public const string CreateJoint2D = "forge.physics2d.create_joint";
    /// <summary>Length threshold in world units.</summary>
    public static bool ValidJointThreshold(int value) => value is >= 1 and <= 50000;
    /// <summary>World-unit half extents for an authored area; native SI limits apply at runtime.</summary>
    public static bool ValidAreaExtents(int halfWidth, int halfHeight) =>
        halfWidth is >= 1 and <= 50000 && halfHeight is >= 1 and <= 50000;
    /// <summary>Layer follows editor numbering (1–8); mask uses eight category bits.</summary>
    public static bool ValidRayFilter(int layer, int mask) => layer is >= 1 and <= 8 && mask is >= 0 and <= 255;
    /// <summary>Jolt query mask: static (1), dynamic (2), or both (3).</summary>
    public static bool ValidRay3DMask(int mask) => mask is >= 1 and <= 3;
    public const string End = "forge.flow.end";
    public const string FunctionEntry = "forge.function.entry";
    public const string CallFunction = "forge.function.call";
    public const string ReturnFunction = "forge.function.return";
    public const string ChangeHealth = "forge.game.change_health";
    public const string PlayerSpeed = "forge.player.speed_percent";
    public const string ApplyImpulse2D = "forge.physics2d.apply_impulse";
    public const string SetVelocity2D = "forge.physics2d.set_velocity";
    public const string SetAngularVelocity2D = "forge.physics2d.set_angular_velocity";
    public const string ApplyAngularImpulse2D = "forge.physics2d.apply_angular_impulse";
    /// <summary>Angular graph values use tenths rad/s or hundredths kg*m²/s.</summary>
    public static bool ValidAngularValue(string type,int value) =>
        value is >= -1000 and <= 1000 && (type == SetAngularVelocity2D || type == ApplyAngularImpulse2D && value != 0);
    public const int MaxVelocityTenths = 1000;
    public const int MaxImpulseTenths = 1000;
    /// <summary>Linear commands use two axes; angular commands use one signed value.</summary>
    public static bool IsPairPhysics2DCommand(string type)=>type is ApplyImpulse2D or SetVelocity2D;
    public static bool IsPhysics2DCommand(string type)=>IsPairPhysics2DCommand(type)||type is SetAngularVelocity2D or ApplyAngularImpulse2D;

    /// <summary>Null denotes a variable; known constants follow the unchanged physical command range.</summary>
    public static bool ValidPhysics2DConstants(string type,int? first,int? second)
    {
        static bool InRange(int? value)=>value is null or >=-1000 and <=1000;
        return InRange(first)&&InRange(second)&&(type switch
        {
            ApplyImpulse2D=>!(first==0&&second==0),
            SetVelocity2D=>true,
            SetAngularVelocity2D=>second is null,
            ApplyAngularImpulse2D=>second is null&&first!=0,
            _=>false
        });
    }
    public const string Win = "forge.game.win";
    public const string Lose = "forge.game.lose";
    public const string ChangeScene = "forge.game.change_scene";
    public const string FollowCamera = "forge.camera.follow_entity";
    public const string ZoomCamera = "forge.camera.zoom_percent";
    public const string ResetCamera = "forge.camera.reset";
    public const string SetVisible = "forge.game.set_visible";
    public const string SetOpacity = "forge.sprite.set_opacity";
    public const string SetMirror = "forge.sprite.set_mirror";
    public const string SetTint = "forge.sprite.set_tint";
    public const string SetColor3D = "forge.material3d.set_color";
    public const string SetVisible3D = "forge.material3d.set_visible";
    public const string SetVelocity3D = "forge.physics3d.set_velocity";
    public const string SetAngularVelocity3D = "forge.physics3d.set_angular_velocity";
    public const string ApplyImpulse3D = "forge.physics3d.apply_impulse";
    public const string ApplyAngularImpulse3D = "forge.physics3d.apply_angular_impulse";

    /// <summary>Four 3D commands address only authored dynamic spatial bodies.</summary>
    public static bool IsMotion3D(string type) => type is SetVelocity3D or SetAngularVelocity3D or ApplyImpulse3D or ApplyAngularImpulse3D;
    /// <summary>Each signed XYZ component is expressed in tenths of SI units, including a zero velocity.</summary>
    public static int Motion3DLimit(string type) => type switch
    {
        SetVelocity3D => 1000, SetAngularVelocity3D => 250,
        ApplyImpulse3D or ApplyAngularImpulse3D => 100000, _ => -1
    };
    /// <summary>Impulses require a nonzero vector; speed commands may stop a dynamic body.</summary>
    public static bool ValidMotion3D(string type, int x, int y, int z)
    {
        int max = Motion3DLimit(type);
        return max >= 0 && x >= -max && x <= max && y >= -max && y <= max && z >= -max && z <= max &&
            (type is SetVelocity3D or SetAngularVelocity3D || x != 0 || y != 0 || z != 0);
    }

    public const int MaxSpriteTint = 0xFFFFFF;
    public const string ParticleBurst = "forge.particle2d.burst";
    public const int MaxParticleBurst = 128;
    public const string SetLightIntensity = "forge.light2d.set_intensity";
    public const string SetLightCone = "forge.light2d.set_cone";
    public const string SetLightRadius = "forge.light2d.set_radius";
    public const string SetLightColor = "forge.light2d.set_color";
    public const string SetLightTint = "forge.light2d.set_tint";
    public const string SetAmbientLight = "forge.light2d.set_ambient";
    public const string SetPosition2D = "forge.transform2d.set_position";
    public const string SetRotation2D = "forge.transform2d.set_rotation";
    public const string Translate2D = "forge.transform2d.translate";
    public const string Rotate2D = "forge.transform2d.rotate";
    public const string SetScale2D = "forge.transform2d.set_scale";
    public const string ReadTransform2D = "forge.transform2d.read_int";
    public const string ReadPosition3D = "forge.transform3d.read_position_int";
    public const string ReadPose3D = "forge.transform3d.read_pose_int";
    public const string SetPosition3D = "forge.transform3d.set_position";
    public const string Translate3D = "forge.transform3d.translate";
    public const string SetScale3D = "forge.transform3d.set_scale";
    public const string SetRotation3D = "forge.transform3d.set_rotation";
    public const string Rotate3D = "forge.transform3d.rotate";
    /// <summary>Absolute and relative Euler commands use tenths of degrees.</summary>
    public static bool IsRotation3DCommand(string type) => type is SetRotation3D or Rotate3D;
    /// <summary>Bound independent literal angles; reject a fully constant zero relative rotation.</summary>
    public static bool ValidRotation3DConstants(bool relative,int? x,int? y,int? z)
    {
        static bool Axis(int? axis)=>!axis.HasValue||axis.Value is >=-3600 and <=3600;
        return Axis(x)&&Axis(y)&&Axis(z)&&(!relative||x!=0||y!=0||z!=0);
    }

    /// <summary>Identify the position and displacement commands independently from scale.</summary>
    public static bool IsPosition3DCommand(string type) => type is SetPosition3D or Translate3D;

    /// <summary>Free 3D transform commands share the same ownership restriction.</summary>
    public static bool IsFreeTransform3DCommand(string type) => type is SetPosition3D or Translate3D or SetScale3D or SetRotation3D or Rotate3D;

    /// <summary>Signed displacement in tenths of metres; a zero vector does not move an object.</summary>
    public static bool ValidTranslation3D(int x,int y,int z) => ValidPosition3D(x,y,z)&&(x!=0||y!=0||z!=0);

    /// <summary>Validate known literal axes; graph-variable axes are constrained at dispatch, and a fully literal zero displacement is invalid.</summary>
    public static bool ValidPosition3DConstants(bool relative,int? x,int? y,int? z)
    {
        static bool Axis(int? axis)=>!axis.HasValue||axis.Value is >=-1000 and <=1000;
        return Axis(x)&&Axis(y)&&Axis(z)&&(!relative||x!=0||y!=0||z!=0);
    }

    /// <summary>Scale percentages corresponding to the authored nondegenerate 0.05…20 scale bounds.</summary>
    public static bool ValidScale3DConstants(int? x,int? y,int? z)
    {
        static bool Axis(int? axis)=>!axis.HasValue||axis.Value is >=5 and <=2000;
        return Axis(x)&&Axis(y)&&Axis(z);
    }

    /// <summary>Absolute signed coordinates in tenths of metres within the authored ±100 m bounds.</summary>
    public static bool ValidPosition3D(int x,int y,int z) =>
        x is >=-1000 and <=1000 && y is >=-1000 and <=1000 && z is >=-1000 and <=1000;

    /// <summary>Fixed spatial axes only; no arbitrary component paths or runtime expressions.</summary>
    public static bool IsPosition3DSource(string? source) => source is "position_x" or "position_y" or "position_z";

    /// <summary>Native Euler angles in degrees and independent scale percentages.</summary>
    public static bool IsPose3DSource(string? source) =>
        source is "rotation_x_degrees" or "rotation_y_degrees" or "rotation_z_degrees" or "scale_x_percent" or "scale_y_percent" or "scale_z_percent";

    /// <summary>Stable read-only pose fields; no arbitrary component paths are accepted.</summary>
    public static bool IsTransformReadSource(string? source) =>
        source is "position_x" or "position_y" or "rotation_degrees" or "scale_x_percent" or "scale_y_percent";

    /// <summary>Both relative translation axes and rotation use tenths for small fixed-tick movements.</summary>
    public static bool ValidTranslation2D(int x, int y) => x is >= -10000 and <= 10000 && y is >= -10000 and <= 10000 && (x != 0 || y != 0);
    public static bool ValidRotationDelta2D(int degrees) => degrees is >= -3600 and <= 3600 && degrees != 0;
    public static bool IsPositionCommand(string type) => type is SetPosition2D or Translate2D;
    /// <summary>Position and size commands use two independently authored integer axes.</summary>
    public static bool IsPairTransformCommand(string type) => IsPositionCommand(type) || type == SetScale2D;
    public static bool IsTransformCommand(string type) => IsPairTransformCommand(type) || type is SetRotation2D or Rotate2D;

    /// <summary>Native scale is positive and at most 10; authored percent supports 0.01 to 10.</summary>
    public static bool ValidScale2D(int x, int y) => x is >= 1 and <= 1000 && y is >= 1 and <= 1000;

    /// <summary>Validate known constants while a null numeric operand represents an Int32 variable resolved at dispatch.</summary>
    public static bool ValidTransformConstants(string type, int? first, int? second)
    {
        static bool InRange(int? value, int min, int max) => value is not int n || n >= min && n <= max;
        return type switch
        {
            SetPosition2D => InRange(first,-10000,10000) && InRange(second,-10000,10000),
            Translate2D => InRange(first,-10000,10000) && InRange(second,-10000,10000) && !(first == 0 && second == 0),
            SetScale2D => InRange(first,1,1000) && InRange(second,1,1000),
            SetRotation2D => second is null && InRange(first,-360,360),
            Rotate2D => second is null && InRange(first,-3600,3600) && first != 0,
            _ => false
        };
    }

    /// <summary>Absolute world positions follow the Native Core authoring range.</summary>
    public static bool ValidPosition2D(int x, int y) => x is >= -10000 and <= 10000 && y is >= -10000 and <= 10000;

    /// <summary>Absolute rotation in whole degrees; zero restores the unrotated pose.</summary>
    public static bool ValidRotation2D(int degrees) => degrees is >= -360 and <= 360;
    public const string ControlAnimation = "forge.animation.control";
    public const string SelectAnimation = "forge.animation.select_clip";
    public const string BranchAnimationClip = "forge.animation.branch_active_clip";
    public const string ReadAnimationState = "forge.animation.read_int";

    /// <summary>Stable and bounded fields from a committed animation cursor.</summary>
    public static bool IsAnimationReadSource(string? source) =>
        source is "frame" or "sequence" or "progress_percent" or "paused" or "finished" or "frame_count" or "sequence_length";

    /// <summary>Maps the stable authored action to its bounded runtime command value.</summary>
    public static bool TryAnimationAction(string? action, out GraphAnimationAction parsed)
    {
        parsed = action switch
        {
            "pause" => GraphAnimationAction.Pause,
            "resume" => GraphAnimationAction.Resume,
            "restart" => GraphAnimationAction.Restart,
            _ => (GraphAnimationAction)(-1)
        };
        return (int)parsed >= 0;
    }
    public const string SetHudVisible = "forge.ui.set_visible";
    public const string SetHudText = "forge.ui.set_text";
    public const string SetHudButtonText = "forge.ui.set_button_text";
    public const string SetHudButtonEnabled = "forge.ui.set_button_enabled";
    /// <summary>A bounded, nonblank plain HUD caption; line breaks and tabs are allowed.</summary>
    public static bool ValidHudText(string? text) => text is { Length: > 0 and <= 300 } &&
        !string.IsNullOrWhiteSpace(text) && text.All(ch => !char.IsControl(ch) || ch is '\r' or '\n' or '\t');
    public const string PlayAudio = "forge.audio.play";
    public const string PlayMaterialAudio = "forge.audio.play_material";
    public const string StopAudio = "forge.audio.stop";
    public const string SetAudioVolume = "forge.audio.set_volume";
    public const string StoreSessionInt = "forge.session.store_int";
    public const string LoadSessionInt = "forge.session.load_int";
    /// <summary>One typed signal to an explicitly supported authored C# behaviour.</summary>
    public const string SendBehaviourInt = "forge.csharp.signal_int";
    public const string RotationSetAngleSignal = GraphIntEndpointCatalog.RotationSetAngle;
    public const string RotationSetSpeedSignal = GraphIntEndpointCatalog.RotationSetSpeed;
    public const string BehaviourIntEvent = "forge.event.csharp_int";
    public const string RotationAngleSetEvent = GraphIntEndpointCatalog.RotationAngleSet;
    public const string RotationSpeedChangedEvent = GraphIntEndpointCatalog.RotationSpeedChanged;

    public const string CommandSessionInt = "forge.session.command_int";
    public const string BranchSessionInt = "forge.session.compare_int";

    /// <summary>Stable allowlisted operations for direct shared Int32 nodes.</summary>
    public static bool IsSessionDirect(string type) => type is CommandSessionInt or BranchSessionInt;
    public static bool IsSessionOperation(string type,string? operation) => type switch
    {
        CommandSessionInt => operation is "set" or "add" or "subtract",
        BranchSessionInt => operation is "eq" or "ne" or "lt" or "le" or "gt" or "ge",
        _ => false
    };
    public const string ReadGameInt = "forge.game.read_int";

    /// <summary>Allowlisted host counter names; arbitrary properties and paths are not supported.</summary>
    public static bool IsGameReadSource(string? source) => source is "health" or "collected" or "goal" or "speed_percent" or "player_moving";

    /// <summary>Validates signed impulse axes in tenths of newton-seconds.</summary>
    public static bool ValidImpulse(int x, int y) => x is >= -MaxImpulseTenths and <= MaxImpulseTenths &&
        y is >= -MaxImpulseTenths and <= MaxImpulseTenths && (x != 0 || y != 0);

    /// <summary>Validates signed speed axes in tenths of metres per second, including a complete stop.</summary>
    public static bool ValidVelocity(int x, int y) => x is >= -MaxVelocityTenths and <= MaxVelocityTenths && y is >= -MaxVelocityTenths and <= MaxVelocityTenths;

    /// <summary>Identifies comparisons whose two flow ports must both be wired.</summary>
    public static bool IsBranch(string type) => type is BranchIntGe or BranchIntGt or BranchIntLe or BranchIntLt or BranchIntEq or BranchIntNe;

    /// <summary>Integer operations share the same variable UUID and constant Int32 properties.</summary>
    public static bool IsInteger(string type) => type is SetInt or AddInt or SubtractInt or MultiplyInt or DivideInt or ModuloInt || IsBranch(type);

    /// <summary>Session nodes transfer Int32 values between a local variable and a named session slot.</summary>
    public static bool IsSession(string type) => type is StoreSessionInt or LoadSessionInt;

    /// <summary>These operations cannot accept a zero constant operand.</summary>
    public static bool RequiresNonZero(string type) => type is DivideInt or ModuloInt;

    /// <summary>Returns the fixed flow ports for a supported node. There are no arbitrary executable node payloads.</summary>
    public static GraphPort[] Ports(string type)
    {
        static GraphPort Input() => new() { Id = "in", Direction = "input", DataType = "Flow", Cardinality = "multiple" };
        static GraphPort Output(string id) => new() { Id = id, Direction = "output", DataType = "Flow", Cardinality = "single" };
        return type switch
        {
            Start or UserEvent or TriggerEnter or TriggerExit or ContactEnter or ContactExit or ContactEnter3D or ContactExit3D or SensorEnter3D or SensorExit3D or SensorEnter or SensorExit or Timer or SessionIntChanged or KeyDown or KeyUp or UiClick or MovementStart or MovementStop or AnimationCompleted or AnimationMarker or BehaviourIntEvent or FunctionEntry => [Output("out")],
            CallFunction or EmitUserEvent or ReadTileRouteLength2D or Message or MessageInt or ClearMessage or RandomInt or SetInt or AddInt or SubtractInt or MultiplyInt or DivideInt or ModuloInt or ChangeHealth or PlayerSpeed or ApplyImpulse2D or SetVelocity2D or SetAngularVelocity2D or ApplyAngularImpulse2D or BreakJoint2D or CreateJoint2D or Win or Lose or ChangeScene or SetVisible or SetOpacity or SetMirror or SetTint or SetColor3D or SetVisible3D or SetVelocity3D or SetAngularVelocity3D or ApplyImpulse3D or ApplyAngularImpulse3D or ParticleBurst or SetLightIntensity or SetLightCone or SetLightRadius or SetLightColor or SetLightTint or SetAmbientLight or SetPosition2D or SetRotation2D or Translate2D or Rotate2D or SetScale2D or ReadTransform2D or ReadPosition3D or ReadPose3D or SetPosition3D or Translate3D or SetScale3D or SetRotation3D or Rotate3D or ReadLinearSpeed3D or ReadAngularSpeed3D or ReadSphereCount3D or ControlAnimation or SelectAnimation or ReadAnimationState or SetHudVisible or SetHudText or SetHudButtonText or SetHudButtonEnabled or StoreSessionInt or LoadSessionInt or CommandSessionInt or SendBehaviourInt or ReadGameInt or PlayAudio or PlayMaterialAudio or StopAudio or SetAudioVolume or FollowCamera or ZoomCamera or ResetCamera => [Input(), Output("out")],
            BranchSessionInt or BranchAnimationClip or BranchIntGe or BranchIntGt or BranchIntLe or BranchIntLt or BranchIntEq or BranchIntNe or BranchDistance2D or BranchRay2D or BranchTileRoute2D or BranchRay3D or BranchLastContact3D or BranchPersistentContact3D or BranchSensorContact3D or BranchGround3D or BranchSphere3D or BranchArea2D or BranchJointLength2D or BranchBodySpeed2D or BranchLinearSpeed3D or BranchAngularSpeed3D => [Input(), Output("true"), Output("false")],
            End or ReturnFunction => [Input()],
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
    }
}

internal enum Op { Entry, Message, SetInt, AddInt, BranchGe, End, ChangeHealth, Win, Lose, ChangeScene, SubtractInt, MultiplyInt, DivideInt, ModuloInt, BranchGt, BranchLe, BranchLt, BranchEq, BranchNe, SetVisible, MessageInt, ClearMessage, SetHudVisible, StoreSessionInt, LoadSessionInt, CommandSessionInt, BranchSessionInt, SendBehaviourInt, PlayAudio, StopAudio, SetAudioVolume, FollowCamera, ZoomCamera, ResetCamera, ReadGameInt, ControlAnimation, SelectAnimation, BranchAnimationClip, ReadAnimationState, PlayerSpeed, ApplyImpulse2D, SetOpacity, SetLightIntensity, SetAmbientLight, BranchRay, BranchTileRoute, ReadTileRouteLength, BranchRay3D, BranchArea, BranchJointLength, BreakJoint, CreateJoint, SetVelocity2D, BranchBodySpeed, SetAngularVelocity2D, ApplyAngularImpulse2D, SetPosition2D, SetRotation2D, Translate2D, Rotate2D, SetScale2D, ReadTransform2D, SetMirror, ParticleBurst, SetTint, SetColor3D, SetVisible3D, SetVelocity3D, SetAngularVelocity3D, ApplyImpulse3D, ApplyAngularImpulse3D, BranchLinearSpeed3D, BranchAngularSpeed3D, ReadLinearSpeed3D, ReadAngularSpeed3D, BranchSphere3D, ReadSphereCount3D, BranchLastContact3D, BranchPersistentContact3D, BranchSensorContact3D, BranchGround3D, ReadPosition3D, ReadPose3D, SetPosition3D, Translate3D, SetScale3D, SetRotation3D, Rotate3D, SetLightCone, SetLightRadius, SetLightColor, SetLightTint, PlayMaterialAudio, CallFunction, ReturnFunction, SetHudText, SetHudButtonText, SetHudButtonEnabled, RandomInt, BranchDistance2D, EmitUserEvent }
internal readonly record struct Instruction(Guid Node, Op Code, int Next, int FalseNext, int Slot, int Value, string? Message, Guid Target = default, int OperandSlot = -1, bool LoopAudio = false, Guid SecondaryTarget = default, int SecondaryValue = 0, bool IncludeRaySensors = false, int AreaHalfWidth = 0, int AreaHalfHeight = 0, GraphJointCreation? JointCreation = null, int SecondaryOperandSlot = -1, int TertiaryValue = 0, int TertiaryOperandSlot = -1, FunctionCallBindings? FunctionBindings = null)
{
    internal bool CoincidentClear { get; init; }
}
internal readonly record struct TimerEntry(Guid Node, int Instruction, int IntervalTicks, bool Repeat, int WatchSlot, int Direction, int Threshold, string? WatchKey = null);

/// <summary>Pair identity: unordered solid or 3D sensor, directed 2D sensor/visitor.</summary>
public readonly record struct GraphContactPair(Guid First, Guid Second)
{
    /// <summary>True for sensors (directed 2D, canonical 3D); false for solid contacts.</summary>
    public bool Sensor { get; init; }
    /// <summary>Canonicalize solid pairs, preserving the directional 2D sensor/visitor contract.</summary>
    public static GraphContactPair Create(Guid first, Guid second, bool sensor = false) =>
        sensor ? new GraphContactPair(first, second) { Sensor = true } : first.CompareTo(second) < 0 ? new(first, second) : new(second, first);
    /// <summary>Both 3D solver pairs and 3D sensors are unordered, with distinct kinds.</summary>
    public static GraphContactPair Create3D(Guid first,Guid second,bool sensor=false) => Create(first,second) with{Sensor=sensor};
}

/// <summary>Immutable compiled IR owned by the compiler; each world creates its own mutable instance.</summary>
public sealed class CompiledGraph
{
    public const int IrVersion = 1;
    public Guid GraphId { get; }
    public bool HasHealthCommands => Instructions.Any(i => i.Code == Op.ChangeHealth);
    public bool HasTimers => Timers.Length != 0;
    public bool HasKeyBindings => KeyDownEntries.Count != 0 || KeyUpEntries.Count != 0;
    public bool HasUiBindings => UiClickEntries.Count != 0;
    public bool HasMovementBindings => MovementStart.Length != 0 || MovementStop.Length != 0;
    public bool HasAnimationCompletionBindings => AnimationCompletionEntries.Count != 0;
    public bool HasAnimationMarkerBindings => AnimationMarkerEntries.Count != 0;
    /// <summary>Unique authored contact pairs in deterministic order, copied for the host.</summary>
    public GraphContactPair[] ContactPairs => ContactEntries.Keys.Concat(ContactExits.Keys).Distinct()
        .OrderBy(pair => pair.Sensor).ThenBy(pair => pair.First).ThenBy(pair => pair.Second).ToArray();
    /// <summary>Unique canonical 3D pairs; kept separate from Box2D even if UUID values match.</summary>
    public GraphContactPair[] ContactPairs3D => ContactEntries3D.Keys.Concat(ContactExits3D.Keys).Distinct()
        .OrderBy(pair => pair.Sensor).ThenBy(pair => pair.First).ThenBy(pair => pair.Second).ToArray();
    /// <summary>Returns a copy of the explicitly referenced project-local clips.</summary>
    public string[] AudioAssets => Instructions.Where(i => i.Code is Op.PlayAudio or Op.StopAudio or Op.SetAudioVolume)
        .Select(i => i.Message!).Distinct(StringComparer.Ordinal).ToArray();
    /// <summary>Enabled entity identities whose shared material sound is requested by an explicit action.</summary>
    public Guid[] MaterialAudioTargets => Instructions.Where(i => i.Code == Op.PlayMaterialAudio)
        .Select(i => i.Target).Distinct().Order().ToArray();
    /// <summary>Exact known shared-key writers in the compiled graph; reads and watchers do not write.</summary>
    public string[] SessionWriteKeys => Instructions.Where(i=>i.Code is Op.CommandSessionInt or Op.StoreSessionInt)
        .Select(i=>i.Message!).Distinct(StringComparer.Ordinal).ToArray();
    internal bool HasSessionCommands { get; }
    internal Instruction[] Instructions { get; }
    internal Dictionary<Guid, int> VariableSlots { get; }
    internal Dictionary<Guid, string> VariableNames { get; }
    internal Dictionary<int, (Guid Id, string Name)> DebugSlots { get; }
    internal Dictionary<Guid, string> NodeTypes { get; }
    internal Dictionary<Guid, Guid> EventOwners { get; }
    internal bool EventOwnershipKnown { get; }
    internal int[] InitialValues { get; }
    internal int Start { get; }
    internal int[] MovementStart { get; }
    internal int[] MovementStop { get; }
    internal Dictionary<(Guid Entity, Guid Clip), int> AnimationCompletionEntries { get; }
    internal Dictionary<(Guid Entity, Guid Marker), int> AnimationMarkerEntries { get; }
    internal Dictionary<(Guid Source,string Name),int> BehaviourEventEntries {get;}
    internal Dictionary<Guid, int> TriggerEntries { get; }
    internal Dictionary<Guid, int> TriggerExits { get; }
    internal Dictionary<GraphContactPair, int> ContactEntries { get; }
    internal Dictionary<GraphContactPair, int> ContactExits { get; }
    internal Dictionary<GraphContactPair, int> ContactEntries3D { get; }
    internal Dictionary<GraphContactPair, int> ContactExits3D { get; }
    internal TimerEntry[] Timers { get; }
    internal Dictionary<Guid,string>? SessionWatchKeys { get; }
    internal Dictionary<string, int[]> KeyDownEntries { get; }
    internal Dictionary<string, int[]> KeyUpEntries { get; }
    internal Dictionary<Guid, int> UiClickEntries { get; }

    internal CompiledGraph(Guid graphId, Instruction[] instructions, Dictionary<Guid, int> slots, int[] values,
        int start, Dictionary<Guid, int> triggers, Dictionary<Guid, int> exits,
        Dictionary<GraphContactPair, int> contactEntries, Dictionary<GraphContactPair, int> contactExits,
        Dictionary<GraphContactPair, int> contactEntries3D, Dictionary<GraphContactPair, int> contactExits3D,
        Dictionary<Guid, string> variableNames, Dictionary<int, (Guid Id, string Name)> debugSlots, Dictionary<Guid, string> nodeTypes, TimerEntry[] timers,
        Dictionary<string, int[]> keyDowns, Dictionary<string, int[]> keyUps, Dictionary<Guid, int> uiClicks, int[] movementStart, int[] movementStop, Dictionary<(Guid Entity, Guid Clip), int> animationCompletions, Dictionary<(Guid Entity, Guid Marker), int> animationMarkers,Dictionary<(Guid Source,string Name),int> behaviourEvents, Dictionary<Guid,Guid> eventOwners, bool eventOwnershipKnown)
    {
        GraphId = graphId; Instructions = instructions; VariableSlots = slots; InitialValues = values;
        Start = start; TriggerEntries = triggers; TriggerExits = exits;
        ContactEntries = contactEntries; ContactExits = contactExits;
        ContactEntries3D=contactEntries3D;ContactExits3D=contactExits3D;
        VariableNames = variableNames; DebugSlots = debugSlots; NodeTypes = nodeTypes; Timers = timers;
        SessionWatchKeys = timers.Any(t=>t.WatchKey is not null)
            ? timers.Where(t=>t.WatchKey is not null).ToDictionary(t=>t.Node,t=>t.WatchKey!) : null;
        KeyDownEntries = keyDowns; KeyUpEntries = keyUps; UiClickEntries = uiClicks;
        MovementStart = movementStart; MovementStop = movementStop;
        AnimationCompletionEntries = animationCompletions;
        AnimationMarkerEntries = animationMarkers;
        BehaviourEventEntries=behaviourEvents;
        EventOwners=eventOwners; EventOwnershipKnown=eventOwnershipKnown;
        HasSessionCommands = instructions.Any(i => i.Code is Op.StoreSessionInt or Op.LoadSessionInt or Op.CommandSessionInt or Op.BranchSessionInt);
    }

    /// <summary>Creates isolated local graph variables; an optional game session shares only explicit named values.</summary>
    public GraphInstance Instantiate(int maxSteps = GraphCompiler.MaxExecutionSteps, GraphSessionState? session = null) => new(this, maxSteps, session);
}

/// <summary>Validates source node types, ports, cardinality, references and acyclic execution before publishing IR.</summary>
public static class GraphCompiler
{
    /// <summary>Maximum authored node identities in one graph. Execution uses a separate, unchanged bound.</summary>
    public const int MaxGraphNodes = 1024;
    public const int MaxGraphConnections = MaxGraphNodes * 2;
    public const int MaxExecutionSteps = 256;
    /// <summary>Compatibility alias for callers that previously supplied MaxNodes as the dispatch budget.</summary>
    public const int MaxNodes = MaxExecutionSteps;
    public const int MaxAudioClips = 16;

    /// <summary>Canonical flat project WAV path; excludes traversal, alternate streams, and ambiguous filenames.</summary>
    public static bool IsAudioAssetPath(string? path)
    {
        const string prefix = "Assets/Audio/";
        if (path is null || !path.StartsWith(prefix, StringComparison.Ordinal) ||
            path[prefix.Length..] is not { Length: > 4 and <= 100 } name ||
            !name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) return false;
        string stem = name[..^4];
        if (stem.Trim() != stem || stem.Length == 0 || stem.EndsWith('.') ||
            stem.Any(c => !char.IsLetterOrDigit(c) && c is not ('-' or '_' or ' ' or '.'))) return false;
        string first = stem.Split('.')[0].TrimEnd().ToUpperInvariant();
        return first is not ("CON" or "PRN" or "AUX" or "NUL") &&
            !(first.Length == 4 && (first.StartsWith("COM", StringComparison.Ordinal) ||
                first.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(first[3]));
    }
    public const int MaxTimerTicks = 36000;
    public const int MaxVariables = 32;
    public const int MaxEvents = 64;

    /// <summary>Compiles the supported v1 subset. Optional trigger identities are validated against the owning scene.</summary>
    public static CompiledGraph Compile(GraphDocument graph, IReadOnlySet<Guid>? sceneTriggers = null, IReadOnlySet<Guid>? sceneTargets = null, IReadOnlySet<Guid>? sceneEntities = null, IReadOnlySet<Guid>? sceneButtons = null, IReadOnlySet<Guid>? hudElements = null, IReadOnlySet<Guid>? sceneAnimations = null, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? animationClips = null, IReadOnlySet<Guid>? dynamicBodies = null, IReadOnlySet<Guid>? solidBodies = null, IReadOnlySet<Guid>? angularBodies = null, IReadOnlySet<Guid>? transformTargets = null, IReadOnlySet<Guid>? sceneLights = null, IReadOnlySet<Guid>? sceneEmitters = null, IReadOnlySet<Guid>? sceneObjects3D = null, IReadOnlySet<Guid>? dynamicBodies3D = null, IReadOnlySet<Guid>? physicalBodies3D = null, IReadOnlySet<Guid>? positionTargets3D = null, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>>? animationMarkers = null, IReadOnlySet<Guid>? hudTexts = null, IReadOnlySet<Guid>? behaviourSignals = null, IReadOnlyDictionary<Guid,string>? behaviourKinds = null, IReadOnlySet<Guid>? sceneNativeSensors = null,IReadOnlySet<Guid>? sceneDestructionTargets=null)
    {
        GraphDiagnosticException Error(string code, Guid? node, string detail) => new(code, graph.GraphId, node, detail);
        if (graph.Format != "forge-graph" || graph.SchemaVersion != 1 || graph.GraphId == Guid.Empty ||
            string.IsNullOrWhiteSpace(graph.Name) || graph.Name.Length > 120 || graph.Nodes is null || graph.Nodes.Length is < 1 or > MaxGraphNodes ||
            graph.Variables is null || graph.Variables.Length > MaxVariables || graph.Events is null || graph.Events.Length is < 1 or > MaxEvents ||
            graph.Connections is null || graph.Connections.Length > MaxGraphConnections || graph.Functions is null || graph.Functions.Length > GraphFunction.MaxFunctions ||
            graph.ExposedParameters is not { Length: 0 })
            throw Error("GRAPH_FORMAT", null, "Unsupported or out-of-bounds graph document.");
        var ids = new HashSet<Guid>();
        bool Unique(Guid id) => id != Guid.Empty && ids.Add(id);
        var slots = new Dictionary<Guid, int>();
        var values = new List<int>();
        foreach (var variable in graph.Variables)
        {
            if (variable is null || !Unique(variable.Id) || string.IsNullOrWhiteSpace(variable.Name) ||
                variable.Name.Length > 80 || variable.DataType != "Int32" || variable.Exposed == true)
                throw Error("GRAPH_VARIABLE", null, "Only unique local Int32 variables are supported.");
            int value = 0;
            if (variable.DefaultValue is JsonElement def && (def.ValueKind != JsonValueKind.Number || !def.TryGetInt32(out value)))
                throw Error("GRAPH_TYPE", null, "Variable default must be Int32.");
            slots.Add(variable.Id, values.Count);
            values.Add(value);
        }

        var nodes = new Dictionary<Guid, int>();
        var ports = new Dictionary<Guid, Dictionary<string, GraphPort>>();
        for (int i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            if (node is null || !Unique(node.Id) || node.NodeVersion != 1 || node.Position is null ||
                !double.IsFinite(node.Position.X) || !double.IsFinite(node.Position.Y) ||
                Math.Abs(node.Position.X) > 100000 || Math.Abs(node.Position.Y) > 100000 || node.Properties is null)
                throw Error("GRAPH_NODE", node?.Id, "Invalid node identity, version or position.");
            GraphPort[] contract;
            try { contract = GraphNodeTypes.Ports(node.NodeTypeId); }
            catch (ArgumentOutOfRangeException) { throw Error("GRAPH_NODE_TYPE", node.Id, "Unsupported node type."); }
            if (node.Ports is not { } authored || authored.Length != contract.Length)
                throw Error("GRAPH_PORT", node.Id, "Missing or unexpected flow ports.");
            var table = new Dictionary<string, GraphPort>(StringComparer.Ordinal);
            foreach (var port in authored)
            {
                if (port is null || contract.FirstOrDefault(p => p.Id == port.Id) is not { } expected ||
                    port.Direction != expected.Direction || port.DataType != expected.DataType ||
                    (port.Cardinality ?? "single") != expected.Cardinality || port.DefaultValue is not null || !table.TryAdd(port.Id, port))
                    throw Error("GRAPH_PORT", node.Id, "Incompatible port contract.");
            }
            nodes.Add(node.Id, i);
            ports.Add(node.Id, table);
        }
        var functionEntries = new Dictionary<Guid, int>();
        var functions = new Dictionary<Guid,GraphFunction>();
        var slotOwners = new Dictionary<int,int>();
        var functionEntryNodes = new HashSet<int>();
        var functionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in graph.Functions)
        {
            if (!GraphFunction.TryRead(source, out var function) || function is null || !Unique(function.Id) ||
                !functionNames.Add(function.Name) || !nodes.TryGetValue(function.EntryNodeId, out int entry) ||
                graph.Nodes[entry].NodeTypeId != GraphNodeTypes.FunctionEntry || !functionEntryNodes.Add(entry))
                throw Error("GRAPH_FUNCTION", function?.EntryNodeId, "Invalid, duplicate or unsupported local function declaration.");
            functionEntries.Add(function.Id, entry);
            functions.Add(function.Id,function);
            foreach(var parameter in function.Inputs.Concat(function.Outputs))
            {
                if(!Unique(parameter.Id))throw Error("GRAPH_FUNCTION",function.EntryNodeId,"Duplicate parameter identity.");
                slotOwners.Add(values.Count,entry);
                slots.Add(parameter.Id,values.Count);values.Add(parameter.DefaultValue);
            }
        }
        var edges = new Dictionary<(Guid Node, string Port), int>();
        var inputs = new HashSet<(Guid From, string Port, Guid To)>();
        foreach (var edge in graph.Connections)
        {
            if (edge is null || !Unique(edge.Id) || !nodes.ContainsKey(edge.FromNodeId) ||
                !nodes.TryGetValue(edge.ToNodeId, out var destination) ||
                string.IsNullOrEmpty(edge.FromPortId) || string.IsNullOrEmpty(edge.ToPortId) ||
                !ports[edge.FromNodeId].TryGetValue(edge.FromPortId, out var output) || output.Direction != "output" ||
                !ports[edge.ToNodeId].TryGetValue(edge.ToPortId, out var input) || input.Direction != "input" || input.DataType != output.DataType ||
                !edges.TryAdd((edge.FromNodeId, edge.FromPortId), destination) ||
                !inputs.Add((edge.FromNodeId, edge.FromPortId, edge.ToNodeId)))
                throw Error("GRAPH_CONNECTION", edge?.FromNodeId, "Invalid connection or output cardinality.");
        }
        int Next(GraphNode node, string port) => edges.TryGetValue((node.Id, port), out int index) ? index :
            throw Error("GRAPH_CONNECTION", node.Id, $"Missing connection: {port}.");
        void Exact(GraphNode node, params string[] names)
        {
            if (node.Properties.Count != names.Length || names.Any(name => !node.Properties.ContainsKey(name)))
                throw Error("GRAPH_PROPERTY", node.Id, "Unexpected or missing node property.");
        }
        Guid Identity(GraphNode node, string key)
        {
            if (!node.Properties.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.String ||
                !value.TryGetGuid(out var id) || id == Guid.Empty)
                throw Error("GRAPH_REFERENCE", node.Id, $"Invalid identity: {key}.");
            return id;
        }
        int IntValue(GraphNode node, string key)
        {
            if (!node.Properties.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number))
                throw Error("GRAPH_TYPE", node.Id, $"Property {key} must be Int32.");
            return number;
        }
        var instructions = new Instruction[graph.Nodes.Length];
        for (int i = 0; i < graph.Nodes.Length; i++)
        {
            var node = graph.Nodes[i];
            var op = node.NodeTypeId switch
            {
                GraphNodeTypes.Start or GraphNodeTypes.UserEvent or GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.ContactEnter or GraphNodeTypes.ContactExit or GraphNodeTypes.ContactEnter3D or GraphNodeTypes.ContactExit3D or GraphNodeTypes.SensorEnter3D or GraphNodeTypes.SensorExit3D or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit or GraphNodeTypes.Timer or GraphNodeTypes.SessionIntChanged or GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp or GraphNodeTypes.UiClick or GraphNodeTypes.MovementStart or GraphNodeTypes.MovementStop or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker or GraphNodeTypes.BehaviourIntEvent or GraphNodeTypes.FunctionEntry => Op.Entry,
                GraphNodeTypes.Message => Op.Message,
                GraphNodeTypes.MessageInt => Op.MessageInt,
                GraphNodeTypes.ClearMessage => Op.ClearMessage,
                GraphNodeTypes.SetInt => Op.SetInt,
                GraphNodeTypes.RandomInt => Op.RandomInt,
                GraphNodeTypes.AddInt => Op.AddInt,
                GraphNodeTypes.SubtractInt => Op.SubtractInt,
                GraphNodeTypes.MultiplyInt => Op.MultiplyInt,
                GraphNodeTypes.DivideInt => Op.DivideInt,
                GraphNodeTypes.ModuloInt => Op.ModuloInt,
                GraphNodeTypes.BranchIntGe => Op.BranchGe,
                GraphNodeTypes.BranchIntGt => Op.BranchGt,
                GraphNodeTypes.BranchIntLe => Op.BranchLe,
                GraphNodeTypes.BranchIntLt => Op.BranchLt,
                GraphNodeTypes.BranchIntEq => Op.BranchEq,
                GraphNodeTypes.BranchIntNe => Op.BranchNe,
                GraphNodeTypes.BranchDistance2D => Op.BranchDistance2D,
                GraphNodeTypes.BranchRay2D => Op.BranchRay,
                GraphNodeTypes.BranchTileRoute2D => Op.BranchTileRoute,
                GraphNodeTypes.ReadTileRouteLength2D => Op.ReadTileRouteLength,
                GraphNodeTypes.BranchRay3D => Op.BranchRay3D,
                GraphNodeTypes.BranchGround3D => Op.BranchGround3D,
                GraphNodeTypes.BranchLastContact3D => Op.BranchLastContact3D,
                GraphNodeTypes.BranchPersistentContact3D => Op.BranchPersistentContact3D,
                GraphNodeTypes.BranchSensorContact3D => Op.BranchSensorContact3D,
                GraphNodeTypes.BranchSphere3D => Op.BranchSphere3D,
                GraphNodeTypes.ReadSphereCount3D => Op.ReadSphereCount3D,
                GraphNodeTypes.BranchArea2D => Op.BranchArea,
                GraphNodeTypes.BranchJointLength2D => Op.BranchJointLength,
                GraphNodeTypes.BranchBodySpeed2D => Op.BranchBodySpeed,
                GraphNodeTypes.BranchLinearSpeed3D => Op.BranchLinearSpeed3D,
                GraphNodeTypes.BranchAngularSpeed3D => Op.BranchAngularSpeed3D,
                GraphNodeTypes.ReadLinearSpeed3D => Op.ReadLinearSpeed3D,
                GraphNodeTypes.ReadAngularSpeed3D => Op.ReadAngularSpeed3D,
                GraphNodeTypes.BreakJoint2D => Op.BreakJoint,
                GraphNodeTypes.CreateJoint2D => Op.CreateJoint,
                GraphNodeTypes.End => Op.End,
                GraphNodeTypes.CallFunction => Op.CallFunction,
                GraphNodeTypes.EmitUserEvent => Op.EmitUserEvent,
                GraphNodeTypes.ReturnFunction => Op.ReturnFunction,
                GraphNodeTypes.ChangeHealth => Op.ChangeHealth,
                GraphNodeTypes.PlayerSpeed => Op.PlayerSpeed,
                GraphNodeTypes.ApplyImpulse2D => Op.ApplyImpulse2D,
                GraphNodeTypes.SetVelocity2D => Op.SetVelocity2D,
                GraphNodeTypes.SetAngularVelocity2D => Op.SetAngularVelocity2D,
                GraphNodeTypes.ApplyAngularImpulse2D => Op.ApplyAngularImpulse2D,
                GraphNodeTypes.Win => Op.Win,
                GraphNodeTypes.Lose => Op.Lose,
                GraphNodeTypes.ChangeScene => Op.ChangeScene,
                GraphNodeTypes.FollowCamera => Op.FollowCamera,
                GraphNodeTypes.ZoomCamera => Op.ZoomCamera,
                GraphNodeTypes.ResetCamera => Op.ResetCamera,
                GraphNodeTypes.SetVisible => Op.SetVisible,
                GraphNodeTypes.SetOpacity => Op.SetOpacity,
                GraphNodeTypes.SetMirror => Op.SetMirror,
                GraphNodeTypes.SetTint => Op.SetTint,
                GraphNodeTypes.SetColor3D => Op.SetColor3D,
                GraphNodeTypes.SetVisible3D => Op.SetVisible3D,
                GraphNodeTypes.SetVelocity3D => Op.SetVelocity3D,
                GraphNodeTypes.SetAngularVelocity3D => Op.SetAngularVelocity3D,
                GraphNodeTypes.ApplyImpulse3D => Op.ApplyImpulse3D,
                GraphNodeTypes.ApplyAngularImpulse3D => Op.ApplyAngularImpulse3D,
                GraphNodeTypes.ParticleBurst => Op.ParticleBurst,
                GraphNodeTypes.SetLightIntensity => Op.SetLightIntensity,
                GraphNodeTypes.SetLightCone => Op.SetLightCone,
                GraphNodeTypes.SetLightRadius => Op.SetLightRadius,
                GraphNodeTypes.SetLightColor => Op.SetLightColor,
                GraphNodeTypes.SetLightTint => Op.SetLightTint,
                GraphNodeTypes.SetAmbientLight => Op.SetAmbientLight,
                GraphNodeTypes.SetPosition2D => Op.SetPosition2D,
                GraphNodeTypes.SetRotation2D => Op.SetRotation2D,
                GraphNodeTypes.Translate2D => Op.Translate2D,
                GraphNodeTypes.Rotate2D => Op.Rotate2D,
                GraphNodeTypes.SetScale2D => Op.SetScale2D,
                GraphNodeTypes.ReadTransform2D => Op.ReadTransform2D,
                GraphNodeTypes.ReadPosition3D => Op.ReadPosition3D,
                GraphNodeTypes.ReadPose3D => Op.ReadPose3D,
                GraphNodeTypes.SetPosition3D => Op.SetPosition3D,
                GraphNodeTypes.Translate3D => Op.Translate3D,
                GraphNodeTypes.SetScale3D => Op.SetScale3D,
                GraphNodeTypes.SetRotation3D => Op.SetRotation3D,
                GraphNodeTypes.Rotate3D => Op.Rotate3D,
                GraphNodeTypes.ControlAnimation => Op.ControlAnimation,
                GraphNodeTypes.SelectAnimation => Op.SelectAnimation,
                GraphNodeTypes.ReadAnimationState => Op.ReadAnimationState,
                GraphNodeTypes.BranchAnimationClip => Op.BranchAnimationClip,
                GraphNodeTypes.SetHudVisible => Op.SetHudVisible,
                GraphNodeTypes.SetHudText => Op.SetHudText,
                GraphNodeTypes.SetHudButtonText => Op.SetHudButtonText,
                GraphNodeTypes.SetHudButtonEnabled => Op.SetHudButtonEnabled,
                GraphNodeTypes.PlayAudio => Op.PlayAudio,
                GraphNodeTypes.PlayMaterialAudio => Op.PlayMaterialAudio,
                GraphNodeTypes.StopAudio => Op.StopAudio,
                GraphNodeTypes.SetAudioVolume => Op.SetAudioVolume,
                GraphNodeTypes.StoreSessionInt => Op.StoreSessionInt,
                GraphNodeTypes.LoadSessionInt => Op.LoadSessionInt,
                GraphNodeTypes.CommandSessionInt => Op.CommandSessionInt,
                GraphNodeTypes.SendBehaviourInt => Op.SendBehaviourInt,
                GraphNodeTypes.BranchSessionInt => Op.BranchSessionInt,
                GraphNodeTypes.ReadGameInt => Op.ReadGameInt,
                _ => throw Error("GRAPH_NODE_TYPE", node.Id, "Unsupported node.")
            };
            bool branch = GraphNodeTypes.IsBranch(node.NodeTypeId) || op is Op.BranchSessionInt or Op.BranchAnimationClip or Op.BranchDistance2D or Op.BranchRay or Op.BranchTileRoute or Op.BranchRay3D or Op.BranchLastContact3D or Op.BranchPersistentContact3D or Op.BranchSensorContact3D or Op.BranchGround3D or Op.BranchSphere3D or Op.BranchArea or Op.BranchJointLength or Op.BranchBodySpeed or Op.BranchLinearSpeed3D or Op.BranchAngularSpeed3D;
            // A linear action at the end of an event may fall through to the normal -1 stop sentinel.
            // Entries and both branches still require explicit destinations. Function scope is checked below.
            int next = op is Op.End or Op.ReturnFunction ? -1 :
                branch ? Next(node,"true") : op == Op.Entry ? Next(node,"out") :
                edges.TryGetValue((node.Id,"out"),out int continuationIndex) ? continuationIndex : -1;
            int other = branch ? Next(node, "false") : -1;
            int slot = -1, value = 0, operandSlot = -1, secondaryValue = 0, areaHalfWidth = 0, areaHalfHeight = 0, secondaryOperandSlot = -1, tertiaryValue = 0, tertiaryOperandSlot = -1;
            string? message = null;
            Guid target = Guid.Empty, secondaryTarget = Guid.Empty;
            bool loopAudio = false, raySensors = false, coincidentClear=false;
            GraphJointCreation? jointCreation = null;
            FunctionCallBindings? functionBindings=null;
            if (op == Op.CallFunction)
            {
                target = Identity(node, "function_id");
                if (!functionEntries.TryGetValue(target, out other))
                    throw Error("GRAPH_REFERENCE", node.Id, "Local function does not exist.");
                if(!GraphFunctionBindings.TryCompile(node,functions[target],slots,out functionBindings))
                    throw Error("GRAPH_FUNCTION_BINDING",node.Id,"Invalid argument or result binding for local function.");
            }
            else if(op==Op.EmitUserEvent)
            {
                Exact(node,"event_id");target=Identity(node,"event_id");
                if(!nodes.TryGetValue(target,out other)||graph.Nodes[other].NodeTypeId!=GraphNodeTypes.UserEvent)
                    throw Error("GRAPH_USER_EVENT_TARGET",node.Id,"The named event receiver does not exist in this graph.");
            }
            else if(op==Op.RandomInt)
            {
                Exact(node,"variable_id","value");
                if(!slots.TryGetValue(Identity(node,"variable_id"),out slot))
                    throw Error("GRAPH_REFERENCE",node.Id,"Random integer requires an Int32 destination.");
                value=IntValue(node,"value");
                if(!GraphNodeTypes.ValidRandomBound(value))
                    throw Error("GRAPH_PROPERTY",node.Id,"Random exclusive upper bound must be 1..1000000.");
            }
            else if (GraphNodeTypes.IsInteger(node.NodeTypeId))
            {
                bool variableOperand = node.Properties.ContainsKey("operand_variable_id");
                Exact(node, "variable_id", variableOperand ? "operand_variable_id" : "value");
                if (!slots.TryGetValue(Identity(node, "variable_id"), out slot))
                    throw Error("GRAPH_REFERENCE", node.Id, "Variable does not exist.");
                if (variableOperand)
                {
                    if (!slots.TryGetValue(Identity(node, "operand_variable_id"), out operandSlot))
                        throw Error("GRAPH_REFERENCE", node.Id, "Operand variable does not exist.");
                }
                else
                {
                    value = IntValue(node, "value");
                    if (GraphNodeTypes.RequiresNonZero(node.NodeTypeId) && value == 0)
                        throw Error("GRAPH_DIVIDE_ZERO", node.Id, "Divisor must not be zero.");
                }
            }
            else if (op is Op.BranchTileRoute or Op.ReadTileRouteLength)
            {
                if(op==Op.ReadTileRouteLength)
                {
                    Exact(node,"entity_id","other_entity_id","padding_cells","variable_id");
                    if(!slots.TryGetValue(Identity(node,"variable_id"),out slot))
                        throw Error("GRAPH_REFERENCE",node.Id,"Tile route length requires an Int32 variable.");
                }
                else Exact(node, "entity_id", "other_entity_id", "padding_cells");
                target=Identity(node,"entity_id");
                secondaryTarget=Identity(node,"other_entity_id");
                if(target==secondaryTarget||(sceneEntities is not null&&(!sceneEntities.Contains(target)||!sceneEntities.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE",node.Id,"Tile route requires two different enabled scene entities.");
                value=IntValue(node,"padding_cells");
                if(!GraphNodeTypes.ValidTileRoutePadding(value))
                    throw Error("GRAPH_TYPE",node.Id,"Tile route padding must be 0–16 cells.");
            }
            else if (op == Op.BranchDistance2D)
            {
                Exact(node, "entity_id", "other_entity_id", "radius");
                target=Identity(node,"entity_id");
                secondaryTarget=Identity(node,"other_entity_id");
                if(target==secondaryTarget||(sceneEntities is not null&&(!sceneEntities.Contains(target)||!sceneEntities.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE",node.Id,"Distance requires two different enabled scene entities.");
                value=IntValue(node,"radius");
                if(!GraphNodeTypes.ValidDistance2D(value))
                    throw Error("GRAPH_TYPE",node.Id,"Distance radius must be 1–500 world units.");
            }
            else if (op == Op.BranchRay)
            {
                coincidentClear=node.Properties.ContainsKey("coincident_clear");
                if(coincidentClear)Exact(node,"entity_id","other_entity_id","layer","mask","include_sensors","coincident_clear");
                else Exact(node,"entity_id","other_entity_id","layer","mask","include_sensors");
                target = Identity(node, "entity_id");
                secondaryTarget = Identity(node, "other_entity_id");
                if (target == secondaryTarget || (sceneEntities is not null &&
                    (!sceneEntities.Contains(target) || !sceneEntities.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE", node.Id, "Ray requires two different enabled scene entities.");
                value = IntValue(node, "layer");
                secondaryValue = IntValue(node, "mask");
                var sensors = node.Properties["include_sensors"];
                if (!GraphNodeTypes.ValidRayFilter(value, secondaryValue) ||
                    sensors.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "Invalid 2D ray filter.");
                raySensors = sensors.GetBoolean();
                if(coincidentClear&&(node.Properties["coincident_clear"].ValueKind!=JsonValueKind.True||raySensors||secondaryValue==0||
                    dynamicBodies is not null&&!dynamicBodies.Contains(target)||solidBodies is not null&&solidBodies.Contains(secondaryTarget)))
                    throw Error("GRAPH_REFERENCE",node.Id,"NPC contact obstruction checks require a dynamic origin, non-solid destination, nonzero mask and no sensors.");
            }
            else if (op == Op.BranchRay3D)
            {
                Exact(node, "from_3d_id", "to_3d_id", "mask");
                target = Identity(node, "from_3d_id");
                secondaryTarget = Identity(node, "to_3d_id");
                if (target == secondaryTarget || (sceneObjects3D is not null &&
                    (!sceneObjects3D.Contains(target) || !sceneObjects3D.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE", node.Id, "3D ray requires two different enabled 3D scene objects.");
                value = IntValue(node, "mask");
                if (!GraphNodeTypes.ValidRay3DMask(value))
                    throw Error("GRAPH_TYPE", node.Id, "Invalid 3D ray mask.");
            }
            else if (op == Op.BranchGround3D)
            {
                Exact(node,"object_3d_id","mask","distance_mm","normal_percent");
                target=Identity(node,"object_3d_id");
                if((sceneObjects3D is not null&&!sceneObjects3D.Contains(target))||
                    (physicalBodies3D is not null&&!physicalBodies3D.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,"3D support requires an enabled physical object.");
                value=IntValue(node,"mask");secondaryValue=IntValue(node,"distance_mm");tertiaryValue=IntValue(node,"normal_percent");
                if(!GraphNodeTypes.ValidGround3D(secondaryValue,tertiaryValue,value))
                    throw Error("GRAPH_TYPE",node.Id,"Invalid 3D ground distance, normal or mask.");
            }
            else if (op is Op.BranchLastContact3D or Op.BranchPersistentContact3D or Op.BranchSensorContact3D)
            {
                if(op is Op.BranchPersistentContact3D or Op.BranchSensorContact3D)
                {
                    Exact(node,"from_3d_id","to_3d_id","contact_set");
                    value=IntValue(node,"contact_set");
                    if(!GraphNodeTypes.ValidPersistentContactSet(value))
                        throw Error("GRAPH_TYPE",node.Id,"Invalid 3D persistent contact set.");
                }
                else Exact(node,"from_3d_id","to_3d_id");
                target=Identity(node,"from_3d_id");secondaryTarget=Identity(node,"to_3d_id");
                if(target==secondaryTarget||(sceneObjects3D is not null&&(!sceneObjects3D.Contains(target)||!sceneObjects3D.Contains(secondaryTarget)))||
                    (physicalBodies3D is not null&&(!physicalBodies3D.Contains(target)||!physicalBodies3D.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE",node.Id,"3D solver contact requires two distinct enabled physical objects.");
            }
            else if (GraphNodeTypes.IsSphere3D(node.NodeTypeId))
            {
                if(op==Op.ReadSphereCount3D) Exact(node,"object_3d_id","mask","radius_tenths","variable_id");
                else Exact(node,"object_3d_id","mask","radius_tenths");
                target=Identity(node,"object_3d_id");
                if((sceneObjects3D is not null&&!sceneObjects3D.Contains(target))||
                    (op==Op.ReadSphereCount3D&&!slots.TryGetValue(Identity(node,"variable_id"),out slot)))
                    throw Error("GRAPH_REFERENCE",node.Id,"3D sphere requires an enabled spatial object and, for read, a local Int32 variable.");
                value=IntValue(node,"mask");secondaryValue=IntValue(node,"radius_tenths");
                if(!GraphNodeTypes.ValidRay3DMask(value)||!GraphNodeTypes.ValidSphere3DRadius(secondaryValue))
                    throw Error("GRAPH_TYPE",node.Id,"Invalid 3D sphere radius or mask.");
            }
            else if (op == Op.BranchArea)
            {
                Exact(node, "entity_id", "half_width", "half_height", "layer", "mask", "include_sensors");
                target = Identity(node, "entity_id");
                if (sceneEntities is not null && !sceneEntities.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "Area requires an enabled scene entity.");
                value = IntValue(node, "layer");
                secondaryValue = IntValue(node, "mask");
                areaHalfWidth = IntValue(node, "half_width");
                areaHalfHeight = IntValue(node, "half_height");
                var sensors = node.Properties["include_sensors"];
                if (!GraphNodeTypes.ValidRayFilter(value, secondaryValue) ||
                    !GraphNodeTypes.ValidAreaExtents(areaHalfWidth, areaHalfHeight) ||
                    sensors.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "Invalid 2D area geometry or filter.");
                raySensors = sensors.GetBoolean();
            }
            else if (op == Op.CreateJoint)
            {
                Exact(node, "entity_id", "other_entity_id", "length", "spring", "hertz_tenths", "damping_percent", "collide_connected");
                target = Identity(node, "entity_id");
                secondaryTarget = Identity(node, "other_entity_id");
                if (target == secondaryTarget || (sceneEntities is not null && (!sceneEntities.Contains(target) || !sceneEntities.Contains(secondaryTarget))) ||
                    (solidBodies is not null && (!solidBodies.Contains(target) || !solidBodies.Contains(secondaryTarget))) ||
                    (dynamicBodies is not null && !dynamicBodies.Contains(target) && !dynamicBodies.Contains(secondaryTarget)))
                    throw Error("GRAPH_REFERENCE", node.Id, "Joint requires two different enabled solid bodies, at least one dynamic.");
                var spring = node.Properties["spring"];
                var collide = node.Properties["collide_connected"];
                if (spring.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    collide.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "Invalid joint mode or collision flag.");
                var creation = new GraphJointCreation(target, secondaryTarget, IntValue(node,"length"), spring.GetBoolean(),
                    IntValue(node,"hertz_tenths"), IntValue(node,"damping_percent"), collide.GetBoolean());
                if (!creation.IsValid) throw Error("GRAPH_TYPE", node.Id, "Invalid joint geometry or spring settings.");
                jointCreation = creation;
            }
            else if (GraphNodeTypes.IsSpeed3D(node.NodeTypeId))
            {
                Exact(node,"object_3d_id","speed_tenths");
                target=Identity(node,"object_3d_id");
                if ((sceneObjects3D is not null && !sceneObjects3D.Contains(target)) ||
                    (dynamicBodies3D is not null && !dynamicBodies3D.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,"3D speed condition requires a live dynamic spatial body.");
                value=IntValue(node,"speed_tenths");
                if(!GraphNodeTypes.ValidSpeed3DThreshold(node.NodeTypeId,value))
                    throw Error("GRAPH_TYPE",node.Id,"3D speed threshold outside the positive authored range.");
            }
            else if (op == Op.BranchBodySpeed)
            {
                Exact(node,"entity_id","speed_tenths");
                target=Identity(node,"entity_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (dynamicBodies is not null && !dynamicBodies.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,"Speed condition requires a live dynamic 2D body.");
                value=IntValue(node,"speed_tenths");
                if (!GraphNodeTypes.ValidBodySpeedThreshold(value))
                    throw Error("GRAPH_TYPE",node.Id,"Speed threshold must be 1..1000 tenths of m/s.");
            }
            else if (op is Op.BranchJointLength or Op.BreakJoint)
            {
                if (op == Op.BranchJointLength) Exact(node, "entity_id", "length");
                else Exact(node, "entity_id");
                target = Identity(node, "entity_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (solidBodies is not null && !solidBodies.Contains(target)))
                    throw Error("GRAPH_REFERENCE", node.Id, "Joint owner must be an enabled solid 2D body.");
                if (op == Op.BranchJointLength)
                {
                    value = IntValue(node, "length");
                    if (!GraphNodeTypes.ValidJointThreshold(value))
                        throw Error("GRAPH_TYPE", node.Id, "Joint length must be between 1 and 50000 world units.");
                }
            }
            else if (GraphNodeTypes.IsSpeedRead3D(node.NodeTypeId))
            {
                Exact(node,"object_3d_id","variable_id");
                target=Identity(node,"object_3d_id");
                if ((sceneObjects3D is not null && !sceneObjects3D.Contains(target)) ||
                    (dynamicBodies3D is not null && !dynamicBodies3D.Contains(target)) ||
                    !slots.TryGetValue(Identity(node,"variable_id"),out slot))
                    throw Error("GRAPH_REFERENCE",node.Id,"3D speed read requires a dynamic spatial body and local Int32 variable.");
            }
            else if (op is Op.ReadPosition3D or Op.ReadPose3D)
            {
                Exact(node,"object_3d_id","variable_id","source");
                target=Identity(node,"object_3d_id");
                if ((sceneObjects3D is not null && !sceneObjects3D.Contains(target)) ||
                    !slots.TryGetValue(Identity(node,"variable_id"),out slot))
                    throw Error("GRAPH_REFERENCE",node.Id,"Pose read requires an enabled 3D object and local Int32 variable.");
                var source=node.Properties["source"];
                if (source.ValueKind!=JsonValueKind.String || !(op==Op.ReadPosition3D?GraphNodeTypes.IsPosition3DSource(source.GetString()):GraphNodeTypes.IsPose3DSource(source.GetString())))
                    throw Error("GRAPH_TYPE",node.Id,"Unknown 3D pose field.");
                message=source.GetString();
            }
            else if (op == Op.ReadTransform2D)
            {
                Exact(node,"entity_id","variable_id","source");
                target=Identity(node,"entity_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    !slots.TryGetValue(Identity(node,"variable_id"),out slot))
                    throw Error("GRAPH_REFERENCE",node.Id,"Pose read requires a live scene entity and local Int32 variable.");
                var source=node.Properties["source"];
                if (source.ValueKind!=JsonValueKind.String || !GraphNodeTypes.IsTransformReadSource(source.GetString()))
                    throw Error("GRAPH_TYPE",node.Id,"Unknown 2D transform field.");
                message=source.GetString();
            }
            else if (op == Op.ReadAnimationState)
            {
                Exact(node,"entity_id","variable_id","source");
                target=Identity(node,"entity_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (sceneAnimations is not null && !sceneAnimations.Contains(target)) ||
                    !slots.TryGetValue(Identity(node,"variable_id"),out slot))
                    throw Error("GRAPH_REFERENCE",node.Id,"Animation read requires a live animated entity and local Int32 variable.");
                var source=node.Properties["source"];
                if(source.ValueKind!=JsonValueKind.String || !GraphNodeTypes.IsAnimationReadSource(source.GetString()))
                    throw Error("GRAPH_TYPE",node.Id,"Unknown animation state field.");
                message=source.GetString();
            }
            else if (op == Op.ReadGameInt)
            {
                Exact(node, "variable_id", "source");
                if (!slots.TryGetValue(Identity(node, "variable_id"), out slot))
                    throw Error("GRAPH_REFERENCE", node.Id, "Game counter variable does not exist.");
                var source = node.Properties["source"];
                if (source.ValueKind != JsonValueKind.String || !GraphNodeTypes.IsGameReadSource(source.GetString()))
                    throw Error("GRAPH_TYPE", node.Id, "Unknown game counter source.");
                message = source.GetString();
            }
            else if(op==Op.SendBehaviourInt)
            {
                bool variableOperand=node.Properties.ContainsKey("operand_variable_id");
                Exact(node,"entity_id","signal",variableOperand?"operand_variable_id":"value");
                target=Identity(node,"entity_id");
                if((sceneEntities is not null&&!sceneEntities.Contains(target))||
                    (behaviourSignals is not null&&!behaviourSignals.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,"Target has no compatible authored C# signal.");
                var signal=node.Properties["signal"];
                if(signal.ValueKind!=JsonValueKind.String||!GraphIntEndpointCatalog.IsKnown(signal.GetString(),GraphIntEndpointDirection.Command))
                    throw Error("GRAPH_TYPE",node.Id,"Unknown C# integer signal.");
                message=signal.GetString();
                if(behaviourKinds is not null&&(!behaviourKinds.TryGetValue(target,out var mode)||
                    !GraphIntEndpointCatalog.Supports(mode,message,GraphIntEndpointDirection.Command)))
                    throw Error("GRAPH_REFERENCE",node.Id,"Target does not expose this authored C# command.");
                if(variableOperand)
                {
                    if(!slots.TryGetValue(Identity(node,"operand_variable_id"),out operandSlot))
                        throw Error("GRAPH_REFERENCE",node.Id,"Signal operand variable does not exist.");
                }
                else value=IntValue(node,"value");
            }
            else if (GraphNodeTypes.IsSessionDirect(node.NodeTypeId))
            {
                bool variableOperand = node.Properties.ContainsKey("operand_variable_id");
                Exact(node, "key", "operation", variableOperand ? "operand_variable_id" : "value");
                var key = node.Properties["key"];
                var operation = node.Properties["operation"];
                if (key.ValueKind != JsonValueKind.String || !GraphSessionState.IsValidKey(key.GetString()) ||
                    operation.ValueKind != JsonValueKind.String || !GraphNodeTypes.IsSessionOperation(node.NodeTypeId,operation.GetString()) ||
                    (op == Op.CommandSessionInt && GraphNodeTypes.IsPrivateDestructionKey(key.GetString())))
                    throw Error("GRAPH_TYPE", node.Id, "Invalid session key or operation.");
                message = key.GetString();
                // The operation is compiled to a small fixed integer, never interpreted as executable text.
                secondaryValue = operation.GetString() switch
                {
                    "set" or "eq" => 0, "add" or "ne" => 1, "subtract" or "lt" => 2,
                    "le" => 3, "gt" => 4, "ge" => 5, _ => throw Error("GRAPH_TYPE",node.Id,"Unknown session operation.")
                };
                if (variableOperand)
                {
                    if (!slots.TryGetValue(Identity(node, "operand_variable_id"), out operandSlot))
                        throw Error("GRAPH_REFERENCE", node.Id, "Session operand variable does not exist.");
                }
                else value = IntValue(node, "value");
            }
            else if (GraphNodeTypes.IsSession(node.NodeTypeId))
            {
                Exact(node, "variable_id", "key");
                if (!slots.TryGetValue(Identity(node, "variable_id"), out slot))
                    throw Error("GRAPH_REFERENCE", node.Id, "Session local variable does not exist.");
                var key = node.Properties["key"];
                if (key.ValueKind != JsonValueKind.String || !GraphSessionState.IsValidKey(key.GetString()) ||
                    (op == Op.StoreSessionInt && GraphNodeTypes.IsPrivateDestructionKey(key.GetString())))
                    throw Error("GRAPH_TYPE", node.Id, "Invalid session key.");
                message = key.GetString();
            }
            else if (op == Op.PlayMaterialAudio)
            {
                Exact(node, "entity_id");
                target = Identity(node, "entity_id");
                if (sceneEntities is not null && !sceneEntities.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "Material sound target is not an enabled scene entity.");
            }
            else if (op is Op.PlayAudio or Op.StopAudio or Op.SetAudioVolume)
            {
                if (op == Op.PlayAudio && node.Properties.TryGetValue("loop", out var loop))
                {
                    Exact(node, "asset_path", "volume", "loop");
                    if (loop.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        throw Error("GRAPH_TYPE", node.Id, "Audio loop must be Boolean.");
                    loopAudio = loop.GetBoolean();
                }
                else if (op is Op.PlayAudio or Op.SetAudioVolume) Exact(node, "asset_path", "volume");
                else Exact(node, "asset_path");
                var asset = node.Properties["asset_path"];
                if (asset.ValueKind != JsonValueKind.String || !IsAudioAssetPath(asset.GetString()))
                    throw Error("GRAPH_REFERENCE", node.Id, "Invalid project audio asset path.");
                message = asset.GetString();
                if (op is Op.PlayAudio or Op.SetAudioVolume)
                {
                    value = IntValue(node, "volume");
                    if (value is < 0 or > 100)
                        throw Error("GRAPH_TYPE", node.Id, "Audio volume must be between 0 and 100.");
                }
            }
            else if (op == Op.SetHudVisible)
            {
                Exact(node, "element_id", "visible");
                target = Identity(node, "element_id");
                if (hudElements is not null && !hudElements.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "HUD visibility target is missing from this scene.");
                var flag = node.Properties["visible"];
                if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "HUD visibility must be Boolean.");
                value = flag.GetBoolean() ? 1 : 0;
            }
            else if (op == Op.SetHudButtonEnabled)
            {
                Exact(node, "button_id", "enabled");
                target = Identity(node, "button_id");
                if ((hudElements is not null && !hudElements.Contains(target)) ||
                    (sceneButtons is not null && !sceneButtons.Contains(target)))
                    throw Error("GRAPH_REFERENCE", node.Id, "HUD enabled target must be a button in this scene.");
                var flag = node.Properties["enabled"];
                if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "HUD button enabled flag must be Boolean.");
                value = flag.GetBoolean() ? 1 : 0;
            }
            else if (op is Op.SetHudText or Op.SetHudButtonText)
            {
                bool button = op == Op.SetHudButtonText;
                string targetProperty = button ? "button_id" : "element_id";
                Exact(node, targetProperty, "text");
                target = Identity(node, targetProperty);
                if ((hudElements is not null && !hudElements.Contains(target)) ||
                    (button ? sceneButtons is not null && !sceneButtons.Contains(target) : hudTexts is not null && !hudTexts.Contains(target)))
                    throw Error("GRAPH_REFERENCE", node.Id, button ? "HUD caption target must be a button in this scene." :
                        "HUD text target must be an unbound text element in this scene.");
                var text = node.Properties["text"];
                if (text.ValueKind != JsonValueKind.String || !GraphNodeTypes.ValidHudText(text.GetString()))
                    throw Error("GRAPH_TYPE", node.Id, "HUD caption must be nonblank text of up to 300 characters.");
                message = text.GetString();
            }
            else if (op == Op.FollowCamera)
            {
                Exact(node, "entity_id");
                target = Identity(node, "entity_id");
                if (sceneEntities is not null && !sceneEntities.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "Camera target is not an enabled scene entity.");
            }
            else if (GraphNodeTypes.IsPhysics2DCommand(node.NodeTypeId))
            {
                bool pair=GraphNodeTypes.IsPairPhysics2DCommand(node.NodeTypeId);
                bool firstVariable=node.Properties.ContainsKey("operand_variable_id");
                bool secondVariable=pair&&node.Properties.ContainsKey("secondary_operand_variable_id");
                string firstKey=firstVariable?"operand_variable_id":pair?"x_tenths":"angular_units";
                string secondKey=secondVariable?"secondary_operand_variable_id":"y_tenths";
                if(pair)Exact(node,"entity_id",firstKey,secondKey);
                else Exact(node,"entity_id",firstKey);
                target=Identity(node,"entity_id");
                if((sceneEntities is not null&&!sceneEntities.Contains(target))||
                    (dynamicBodies is not null&&!dynamicBodies.Contains(target))||
                    (!pair&&angularBodies is not null&&!angularBodies.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,pair?"Physics command target must be an enabled dynamic 2D body.":"Angular command requires an unlocked dynamic 2D body.");
                if(firstVariable)
                {
                    if(!slots.TryGetValue(Identity(node,firstKey),out operandSlot))
                        throw Error("GRAPH_REFERENCE",node.Id,"Physics operand variable does not exist.");
                }
                else value=IntValue(node,firstKey);
                if(pair)
                {
                    if(secondVariable)
                    {
                        if(!slots.TryGetValue(Identity(node,secondKey),out secondaryOperandSlot))
                            throw Error("GRAPH_REFERENCE",node.Id,"Physics second operand variable does not exist.");
                    }
                    else secondaryValue=IntValue(node,secondKey);
                }
                if(!GraphNodeTypes.ValidPhysics2DConstants(node.NodeTypeId,firstVariable?null:value,!pair||secondVariable?null:secondaryValue))
                    throw Error("GRAPH_TYPE",node.Id,"Physics constants must be between -1000 and 1000; a literal impulse must not be zero.");
            }
            else if (op == Op.PlayerSpeed)
            {
                Exact(node, "percent");
                value = IntValue(node, "percent");
                if (value is < 0 or > 400)
                    throw Error("GRAPH_TYPE", node.Id, "Player speed must be between 0 and 400 percent.");
            }
            else if (op == Op.ZoomCamera)
            {
                Exact(node, "percent");
                value = IntValue(node, "percent");
                if (value is < 15 or > 400)
                    throw Error("GRAPH_TYPE", node.Id, "Camera zoom must be between 15 and 400 percent.");
            }
            else if (op is Op.SelectAnimation or Op.BranchAnimationClip || node.NodeTypeId == GraphNodeTypes.AnimationCompleted)
            {
                Exact(node, "entity_id", "clip_id");
                target = Identity(node, "entity_id");
                secondaryTarget = Identity(node, "clip_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (sceneAnimations is not null && !sceneAnimations.Contains(target)) ||
                    (animationClips is not null && (!animationClips.TryGetValue(target, out var clips) || !clips.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE", node.Id, "Animation clip is not authored on this enabled scene entity.");
            }
            else if(node.NodeTypeId==GraphNodeTypes.BehaviourIntEvent)
            {
                Exact(node,"entity_id","signal","variable_id");target=Identity(node,"entity_id");
                if((sceneEntities is not null&&!sceneEntities.Contains(target))||(behaviourSignals is not null&&!behaviourSignals.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,"Target has no compatible C# integer event.");
                var endpoint=node.Properties["signal"];
                if(endpoint.ValueKind!=JsonValueKind.String||!GraphIntEndpointCatalog.IsKnown(endpoint.GetString(),GraphIntEndpointDirection.Event)||
                    !slots.TryGetValue(Identity(node,"variable_id"),out slot))
                    throw Error("GRAPH_TYPE",node.Id,"Unknown C# event or missing integer variable.");
                message=endpoint.GetString();
                if(behaviourKinds is not null&&(!behaviourKinds.TryGetValue(target,out var mode)||
                    !GraphIntEndpointCatalog.Supports(mode,message,GraphIntEndpointDirection.Event)))
                    throw Error("GRAPH_REFERENCE",node.Id,"Target does not expose this authored C# event.");
            }
            else if (node.NodeTypeId == GraphNodeTypes.AnimationMarker)
            {
                Exact(node, "entity_id", "marker_id");
                target = Identity(node, "entity_id");
                secondaryTarget = Identity(node, "marker_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (sceneAnimations is not null && !sceneAnimations.Contains(target)) ||
                    (animationMarkers is not null && (!animationMarkers.TryGetValue(target, out var markers) || !markers.Contains(secondaryTarget))))
                    throw Error("GRAPH_REFERENCE", node.Id, "Animation marker is not authored on this enabled scene entity.");
            }
            else if (op == Op.ControlAnimation)
            {
                Exact(node, "entity_id", "action");
                target = Identity(node, "entity_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (sceneAnimations is not null && !sceneAnimations.Contains(target)))
                    throw Error("GRAPH_REFERENCE", node.Id, "Animation target is not an enabled animated scene entity.");
                var action = node.Properties["action"];
                if (action.ValueKind != JsonValueKind.String || !GraphNodeTypes.TryAnimationAction(action.GetString(), out var parsed))
                    throw Error("GRAPH_TYPE", node.Id, "Animation action must be pause, resume or restart.");
                value = (int)parsed;
            }
            else if (op is Op.SetPosition2D or Op.SetRotation2D or Op.Translate2D or Op.Rotate2D or Op.SetScale2D)
            {
                bool pair = GraphNodeTypes.IsPairTransformCommand(node.NodeTypeId);
                bool firstVariable = node.Properties.ContainsKey("operand_variable_id");
                bool secondVariable = pair && node.Properties.ContainsKey("secondary_operand_variable_id");
                string firstKey = firstVariable ? "operand_variable_id" : pair ? "x" : "degrees";
                string secondKey = secondVariable ? "secondary_operand_variable_id" : "y";
                if (pair) Exact(node, "entity_id", firstKey, secondKey);
                else Exact(node, "entity_id", firstKey);
                target = Identity(node, "entity_id");
                if ((sceneEntities is not null && !sceneEntities.Contains(target)) ||
                    (transformTargets is not null && !transformTargets.Contains(target)))
                    throw Error("GRAPH_REFERENCE", node.Id, "Transform target must be an enabled object without a collider, player control or decoration behaviour.");
                if (firstVariable)
                {
                    if (!slots.TryGetValue(Identity(node, firstKey), out operandSlot))
                        throw Error("GRAPH_REFERENCE", node.Id, "Transform variable does not exist.");
                }
                else value = IntValue(node, firstKey);
                if (pair)
                {
                    if (secondVariable)
                    {
                        if (!slots.TryGetValue(Identity(node, secondKey), out secondaryOperandSlot))
                            throw Error("GRAPH_REFERENCE", node.Id, "Transform second variable does not exist.");
                    }
                    else secondaryValue = IntValue(node, secondKey);
                }
                if (!GraphNodeTypes.ValidTransformConstants(node.NodeTypeId,
                    firstVariable ? null : value, !pair || secondVariable ? null : secondaryValue))
                    throw Error("GRAPH_TYPE", node.Id, "Transform constant is outside its authored range or a zero relative shift.");
            }
            else if(op is Op.SetPosition3D or Op.Translate3D or Op.SetScale3D or Op.SetRotation3D or Op.Rotate3D)
            {
                bool variableX=node.Properties.ContainsKey("operand_variable_id");
                bool variableY=node.Properties.ContainsKey("secondary_operand_variable_id");
                bool variableZ=node.Properties.ContainsKey("tertiary_operand_variable_id");
                bool scale=op==Op.SetScale3D;
                bool rotation=op is Op.SetRotation3D or Op.Rotate3D;
                string keyX=variableX?"operand_variable_id":scale?"x_percent":"x_tenths";
                string keyY=variableY?"secondary_operand_variable_id":scale?"y_percent":"y_tenths";
                string keyZ=variableZ?"tertiary_operand_variable_id":scale?"z_percent":"z_tenths";
                Exact(node,"object_3d_id",keyX,keyY,keyZ);
                target=Identity(node,"object_3d_id");
                if((sceneObjects3D is not null&&!sceneObjects3D.Contains(target))||
                    (positionTargets3D is not null&&!positionTargets3D.Contains(target))||
                    (physicalBodies3D is not null&&physicalBodies3D.Contains(target))||
                    (dynamicBodies3D is not null&&dynamicBodies3D.Contains(target)))
                    throw Error("GRAPH_REFERENCE",node.Id,"Transform command requires an enabled 3D object without physics or movement controller.");
                int ResolveAxis(string key,bool isVariable,out int axisSlot)
                {
                    axisSlot=-1;
                    if(!isVariable)return IntValue(node,key);
                    if(!slots.TryGetValue(Identity(node,key),out axisSlot))
                        throw Error("GRAPH_REFERENCE",node.Id,"3D transform variable does not exist.");
                    return 0;
                }
                value=ResolveAxis(keyX,variableX,out operandSlot);
                secondaryValue=ResolveAxis(keyY,variableY,out secondaryOperandSlot);
                tertiaryValue=ResolveAxis(keyZ,variableZ,out tertiaryOperandSlot);
                bool valid=scale
                    ?GraphNodeTypes.ValidScale3DConstants(variableX?null:value,variableY?null:secondaryValue,variableZ?null:tertiaryValue)
                    :rotation?GraphNodeTypes.ValidRotation3DConstants(op==Op.Rotate3D,variableX?null:value,variableY?null:secondaryValue,variableZ?null:tertiaryValue)
                    :GraphNodeTypes.ValidPosition3DConstants(op==Op.Translate3D,variableX?null:value,variableY?null:secondaryValue,variableZ?null:tertiaryValue);
                if(!valid)throw Error("GRAPH_TYPE",node.Id,scale?"3D scale must be within 5…2000 percent.":rotation?"Euler angles must be within ±3600 tenths of degrees; relative rotation cannot be zero.":"3D position or displacement must be within ±1000 tenths of metres; relative displacement cannot be zero.");
            }
            else if (GraphNodeTypes.IsMotion3D(node.NodeTypeId))
            {
                Exact(node, "object_3d_id", "x_tenths", "y_tenths", "z_tenths");
                target = Identity(node, "object_3d_id");
                if ((sceneObjects3D is not null && !sceneObjects3D.Contains(target)) ||
                    (dynamicBodies3D is not null && !dynamicBodies3D.Contains(target)))
                    throw Error("GRAPH_REFERENCE", node.Id, "3D motion target must be an enabled dynamic spatial body.");
                value = IntValue(node, "x_tenths");
                secondaryValue = IntValue(node, "y_tenths");
                tertiaryValue = IntValue(node, "z_tenths");
                if (!GraphNodeTypes.ValidMotion3D(node.NodeTypeId, value, secondaryValue, tertiaryValue))
                    throw Error("GRAPH_TYPE", node.Id, "3D motion vector outside its authored range or zero impulse.");
            }
            else if (op == Op.SetColor3D)
            {
                bool variable = node.Properties.ContainsKey("operand_variable_id");
                Exact(node, "object_3d_id", variable ? "operand_variable_id" : "rgb");
                target = Identity(node, "object_3d_id");
                if (sceneObjects3D is not null && !sceneObjects3D.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "Color target must be an enabled 3D scene object.");
                if (variable)
                {
                    if (!slots.TryGetValue(Identity(node, "operand_variable_id"), out operandSlot))
                        throw Error("GRAPH_REFERENCE", node.Id, "Color operand variable does not exist.");
                }
                else
                {
                    value = IntValue(node, "rgb");
                    if (value is < 0 or > GraphNodeTypes.MaxSpriteTint)
                        throw Error("GRAPH_TYPE", node.Id, "3D RGB outside its authored range.");
                }
            }
            else if (op is Op.SetOpacity or Op.SetMirror or Op.SetTint or Op.ParticleBurst or Op.SetLightIntensity or Op.SetLightCone or Op.SetLightRadius or Op.SetLightColor or Op.SetLightTint or Op.SetAmbientLight)
            {
                bool variable = node.Properties.ContainsKey("operand_variable_id");
                string key = op == Op.SetMirror ? "mode" : (op is Op.SetTint or Op.SetLightColor) ? "rgb" : op == Op.ParticleBurst ? "count" : op == Op.SetLightCone ? "degrees" : op == Op.SetLightRadius ? "radius" : "percent";
                if (op == Op.SetAmbientLight)
                    Exact(node, variable ? "operand_variable_id" : key);
                else
                {
                    Exact(node, "entity_id", variable ? "operand_variable_id" : key);
                    target = Identity(node, "entity_id");
                    if (sceneEntities is not null && !sceneEntities.Contains(target) ||
                        (op is Op.SetLightIntensity or Op.SetLightCone or Op.SetLightRadius or Op.SetLightColor or Op.SetLightTint) && sceneLights is not null && !sceneLights.Contains(target) ||
                        op == Op.ParticleBurst && sceneEmitters is not null && !sceneEmitters.Contains(target))
                        throw Error("GRAPH_REFERENCE", node.Id, "Visual target is not an eligible enabled scene entity.");
                }
                if (variable)
                {
                    if (!slots.TryGetValue(Identity(node, "operand_variable_id"), out operandSlot))
                        throw Error("GRAPH_REFERENCE", node.Id, "Visual operand variable does not exist.");
                }
                else
                {
                    value = IntValue(node, key);
                    if (value < (op == Op.SetLightCone ? 10 : op == Op.SetLightRadius ? 16 : 0) || value > (op == Op.SetLightCone ? 360 : op == Op.SetLightRadius ? 2000 : op == Op.SetMirror ? 3 : (op is Op.SetTint or Op.SetLightColor) ? GraphNodeTypes.MaxSpriteTint : op == Op.ParticleBurst ? GraphNodeTypes.MaxParticleBurst : 100))
                        throw Error("GRAPH_TYPE", node.Id, "Visual value outside its authored range.");
                }
            }
            else if (op is Op.SetVisible or Op.SetVisible3D)
            {
                bool spatial = op == Op.SetVisible3D;
                string key = spatial ? "object_3d_id" : "entity_id";
                Exact(node, key, "visible");
                target = Identity(node, key);
                var targets = spatial ? sceneObjects3D : sceneEntities;
                if (targets is not null && !targets.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "Visual target is not an enabled object in its scene namespace.");
                var flag = node.Properties["visible"];
                if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "Visibility must be Boolean.");
                value = flag.GetBoolean() ? 1 : 0;
            }
            else if (op == Op.ChangeScene)
            {
                Exact(node, "scene_id");
                target = Identity(node, "scene_id");
                if (sceneTargets is not null && !sceneTargets.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "Target scene is not another scene in this project.");
            }
            else if (op == Op.ChangeHealth)
            {
                Exact(node, "value");
                value = IntValue(node, "value");
                if (value is < -100 or > 100)
                    throw Error("GRAPH_TYPE", node.Id, "Health change must be between -100 and 100.");
            }
            else if (op == Op.MessageInt)
            {
                Exact(node, "text", "variable_id");
                if (!slots.TryGetValue(Identity(node, "variable_id"), out slot))
                    throw Error("GRAPH_REFERENCE", node.Id, "Message variable does not exist.");
                var text = node.Properties["text"];
                if (text.ValueKind != JsonValueKind.String || text.GetString() is not { Length: <= 280 } prefix)
                    throw Error("GRAPH_TYPE", node.Id, "Integer message prefix must be a string of up to 280 characters.");
                message = prefix;
            }
            else if (op == Op.Message)
            {
                Exact(node, "text");
                var text = node.Properties["text"];
                if (text.ValueKind != JsonValueKind.String || text.GetString() is not { Length: > 0 and <= 300 } content)
                    throw Error("GRAPH_TYPE", node.Id, "Message must be a nonempty string of up to 300 characters.");
                message = content;
            }
            else if (node.NodeTypeId is GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp)
            {
                Exact(node, "key");
                var key = node.Properties["key"];
                if (key.ValueKind != JsonValueKind.String || !GraphInputKeys.IsSupported(key.GetString()))
                    throw Error("GRAPH_TYPE", node.Id, "Unsupported physical graph key.");
                message = key.GetString();
            }
            else if (node.NodeTypeId == GraphNodeTypes.UiClick)
            {
                Exact(node, "button_id");
                target = Identity(node, "button_id");
                if (sceneButtons is not null && !sceneButtons.Contains(target))
                    throw Error("GRAPH_REFERENCE", node.Id, "HUD button is missing from this scene.");
            }
            else if (node.NodeTypeId == GraphNodeTypes.SessionIntChanged)
            {
                int direction=IntValue(node,"change_direction");
                if(!GraphNodeTypes.IsSessionWatchDirection(direction))
                    throw Error("GRAPH_TYPE",node.Id,"Invalid shared Int32 change direction.");
                if(GraphNodeTypes.IsSessionWatchCrossing(direction))
                {
                    Exact(node,"key","change_direction","watch_threshold");
                    _=IntValue(node,"watch_threshold");
                }
                else Exact(node,"key","change_direction");
                var key=node.Properties["key"];
                if(key.ValueKind!=JsonValueKind.String||!GraphNodeTypes.IsSessionEventKey(key.GetString()))
                    throw Error("GRAPH_TYPE",node.Id,"Shared Int32 watch requires a valid public key or exact destruction event.");
                if(GraphNodeTypes.TryGetDestructionEventTarget(key.GetString(),out Guid destroyedEntity))
                {
                    if(direction!=3||IntValue(node,"watch_threshold")!=1)
                        throw Error("GRAPH_TYPE",node.Id,"Destruction events must observe crossing upward to 1.");
                    if((sceneDestructionTargets??sceneEntities) is {} available&&!available.Contains(destroyedEntity))
                        throw Error("GRAPH_REFERENCE",node.Id,"Destruction event requires a breakable object in this scene.");
                }
                message=key.GetString();
                secondaryValue=direction;
            }
            else if (node.NodeTypeId == GraphNodeTypes.Timer)
            {
                if(node.Properties.ContainsKey("variable_id"))
                {
                    int direction=IntValue(node,"change_direction");
                    if(direction is -2 or 2 or -3 or 3)
                    {
                        Exact(node,"interval_ticks","repeat","variable_id","change_direction","watch_threshold");
                        _=IntValue(node,"watch_threshold");
                    }
                    else Exact(node,"interval_ticks","repeat","variable_id","change_direction");
                    if(!slots.TryGetValue(Identity(node,"variable_id"),out slot))
                        throw Error("GRAPH_REFERENCE",node.Id,"Watched variable does not exist.");
                    if(direction is < -3 or > 3 || IntValue(node,"interval_ticks")!=1 ||
                        node.Properties["repeat"].ValueKind!=JsonValueKind.True)
                        throw Error("GRAPH_TYPE",node.Id,"Change events require a direction and a repeating single tick.");
                }
                else Exact(node, "interval_ticks", "repeat");
                value = IntValue(node, "interval_ticks");
                if (value is < 1 or > MaxTimerTicks ||
                    node.Properties["repeat"].ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw Error("GRAPH_TYPE", node.Id, "Timer interval must be 1–36000 ticks and repeat must be Boolean.");
            }
            else if (GraphNodeTypes.IsContactEvent3D(node.NodeTypeId))
            {
                Exact(node,"from_3d_id","to_3d_id");
                var first=Identity(node,"from_3d_id");
                var second=Identity(node,"to_3d_id");
                if(first==second||(sceneObjects3D is not null&&(!sceneObjects3D.Contains(first)||!sceneObjects3D.Contains(second)))||
                    (physicalBodies3D is not null&&(!physicalBodies3D.Contains(first)||!physicalBodies3D.Contains(second))))
                    throw Error("GRAPH_REFERENCE",node.Id,"3D contact event requires two different enabled physical 3D objects.");
            }
            else if (GraphNodeTypes.IsPairEvent(node.NodeTypeId))
            {
                Exact(node, "entity_id", "other_entity_id");
                var first = Identity(node, "entity_id");
                var second = Identity(node, "other_entity_id");
                bool sensor = GraphNodeTypes.IsSensorEvent(node.NodeTypeId);
                if (first == second || (sceneEntities is not null && (!sceneEntities.Contains(first) || !sceneEntities.Contains(second))) ||
                    (dynamicBodies is not null && !dynamicBodies.Contains(sensor ? second : first)) ||
                    (solidBodies is not null && (!solidBodies.Contains(second) || (!sensor && !solidBodies.Contains(first)))) ||
                    (sensor && (sceneTriggers ?? sceneNativeSensors) is { } sensors && !sensors.Contains(first)))
                    throw Error("GRAPH_REFERENCE", node.Id, sensor
                        ? "Sensor event needs an enabled sensor or independent zone and a different dynamic visitor."
                        : "Contact event needs a dynamic body and a different enabled solid body.");
            }
            else if (node.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit)
            {
                Exact(node, "entity_id");
                var triggerTarget = Identity(node, "entity_id");
                if (sceneTriggers is not null && !sceneTriggers.Contains(triggerTarget))
                    throw Error("GRAPH_REFERENCE", node.Id, "Event trigger is missing from this scene.");
            }
            else Exact(node);
            instructions[i] = new(node.Id, op, next, other, slot, value, message, target, operandSlot, loopAudio, secondaryTarget, secondaryValue, raySensors, areaHalfWidth, areaHalfHeight, jointCreation, secondaryOperandSlot, tertiaryValue, tertiaryOperandSlot, functionBindings){CoincidentClear=coincidentClear};
        }

        var audio = instructions.Where(i => i.Code is Op.PlayAudio or Op.StopAudio or Op.SetAudioVolume)
            .Select(i => i.Message!).Distinct(StringComparer.Ordinal).ToArray();
        if (audio.Length > MaxAudioClips || audio.Distinct(StringComparer.OrdinalIgnoreCase).Count() != audio.Length)
            throw Error("GRAPH_REFERENCE", null, "Audio clip limit or ambiguous filename.");
        int start = -1;
        var movementStart = new List<int>();
        var movementStop = new List<int>();
        var triggers = new Dictionary<Guid, int>();
        var exits = new Dictionary<Guid, int>();
        var contactEntries = new Dictionary<GraphContactPair, int>();
        var contactExits = new Dictionary<GraphContactPair, int>();
        var contactEntries3D = new Dictionary<GraphContactPair, int>();
        var contactExits3D = new Dictionary<GraphContactPair, int>();
        var timers = new List<TimerEntry>();
        var keyDowns = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var keyUps = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        // Legacy unowned handlers retain their global reservation. An explicit distinct owner can
        // share an existing owned binding; event order is the authored GraphDocument.Events order.
        bool inputOwnersValid=GraphEventOwnership.TryRead(graph,out var inputOwners);
        if(!inputOwnersValid)inputOwners.Clear();
        bool AddInput(List<int> listeners,int index)
        {
            Guid? owner=inputOwners.TryGetValue(graph.Nodes[index].Id,out var id)?id:null;
            if(listeners.Any(previous=>GraphEventOwnership.Conflicts(inputOwners,owner,graph.Nodes[previous].Id)))
                return false;
            listeners.Add(index);
            return true;
        }
        bool AddKey(Dictionary<string,List<int>> listeners,string key,int index)
        {
            if(!listeners.TryGetValue(key,out var listenersForKey))listeners.Add(key,listenersForKey=[]);
            return AddInput(listenersForKey,index);
        }
        Dictionary<string,int[]> FreezeKeys(Dictionary<string,List<int>> listeners)=>
            listeners.ToDictionary(pair=>pair.Key,pair=>pair.Value.ToArray(),StringComparer.Ordinal);
        var uiClicks = new Dictionary<Guid, int>();
        var animationCompletions = new Dictionary<(Guid Entity, Guid Clip), int>();
        var behaviourEntries=new Dictionary<(Guid Source,string Name),int>();
        var markerEntries = new Dictionary<(Guid Entity, Guid Marker), int>();
        var entries = new HashSet<int>();
        var userEvents = new HashSet<int>();
        var userEventNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in graph.Events)
        {
            if (entry is null || !Unique(entry.Id) || (entry.EventTypeId!=GraphNodeTypes.UserEvent&&string.IsNullOrWhiteSpace(entry.Name)) ||
                entry.PayloadParameters is not { Length: 0 } || !nodes.TryGetValue(entry.EntryNodeId, out int index) ||
                !entries.Add(index) || graph.Nodes[index].NodeTypeId != entry.EventTypeId)
                throw Error("GRAPH_EVENT", entry?.EntryNodeId, "Invalid or duplicate event entry.");
            if (entry.EventTypeId == GraphNodeTypes.Start && start == -1) start = index;
            else if(entry.EventTypeId==GraphNodeTypes.UserEvent)
            {
                if(!inputOwnersValid||inputOwners.ContainsKey(entry.EntryNodeId))
                    throw Error("GRAPH_EVENT_OWNER",entry.EntryNodeId,"Named user events must be global and unowned.");
                if(!GraphNodeTypes.ValidUserEventName(entry.Name)||!userEventNames.Add(entry.Name))
                    throw Error("GRAPH_USER_EVENT_NAME",entry.EntryNodeId,"Named event titles must be valid and unique within the graph.");
                userEvents.Add(index);
            }
            else if (entry.EventTypeId == GraphNodeTypes.MovementStart && AddInput(movementStart,index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.MovementStop && AddInput(movementStop,index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.AnimationCompleted && animationCompletions.TryAdd(
                (Identity(graph.Nodes[index], "entity_id"), Identity(graph.Nodes[index], "clip_id")), index)) { }
            else if(entry.EventTypeId==GraphNodeTypes.BehaviourIntEvent&&behaviourEntries.TryAdd((instructions[index].Target,instructions[index].Message!),index)){}
            else if (entry.EventTypeId == GraphNodeTypes.AnimationMarker && markerEntries.TryAdd(
                (Identity(graph.Nodes[index], "entity_id"), Identity(graph.Nodes[index], "marker_id")), index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.TriggerEnter &&
                triggers.TryAdd(Identity(graph.Nodes[index], "entity_id"), index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.TriggerExit &&
                exits.TryAdd(Identity(graph.Nodes[index], "entity_id"), index)) { }
            else if (GraphNodeTypes.IsContactEvent3D(entry.EventTypeId)&&
                (entry.EventTypeId is GraphNodeTypes.ContactEnter3D or GraphNodeTypes.SensorEnter3D?contactEntries3D:contactExits3D)
                    .TryAdd(GraphContactPair.Create3D(Identity(graph.Nodes[index],"from_3d_id"),Identity(graph.Nodes[index],"to_3d_id"),GraphNodeTypes.IsSensorEvent3D(entry.EventTypeId)),index)) { }
            else if (GraphNodeTypes.IsPairEvent(entry.EventTypeId) &&
                (entry.EventTypeId is GraphNodeTypes.ContactEnter or GraphNodeTypes.SensorEnter ? contactEntries : contactExits)
                    .TryAdd(GraphContactPair.Create(Identity(graph.Nodes[index], "entity_id"),
                        Identity(graph.Nodes[index], "other_entity_id"), GraphNodeTypes.IsSensorEvent(entry.EventTypeId)), index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.SessionIntChanged)
            {
                if(!inputOwnersValid||inputOwners.ContainsKey(graph.Nodes[index].Id))
                    throw Error("GRAPH_EVENT_OWNER",entry.EntryNodeId,"Shared key watches must be global and unowned.");
                timers.Add(new(graph.Nodes[index].Id,index,1,true,-1,instructions[index].SecondaryValue,
                    graph.Nodes[index].Properties.ContainsKey("watch_threshold")?IntValue(graph.Nodes[index],"watch_threshold"):0,
                    instructions[index].Message!));
            }
            else if (entry.EventTypeId == GraphNodeTypes.Timer)
                timers.Add(new(graph.Nodes[index].Id, index, instructions[index].Value,
                    graph.Nodes[index].Properties["repeat"].GetBoolean(),instructions[index].Slot,
                    instructions[index].Slot<0?0:IntValue(graph.Nodes[index],"change_direction"),
                    graph.Nodes[index].Properties.ContainsKey("watch_threshold")?IntValue(graph.Nodes[index],"watch_threshold"):0));
            else if (entry.EventTypeId == GraphNodeTypes.KeyDown && AddKey(keyDowns,instructions[index].Message!,index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.KeyUp && AddKey(keyUps,instructions[index].Message!,index)) { }
            else if (entry.EventTypeId == GraphNodeTypes.UiClick && uiClicks.TryAdd(instructions[index].Target, index)) { }
            else throw Error("GRAPH_EVENT", entry.EntryNodeId, "Unsupported or duplicate event type/target.");
        }
        foreach(var instruction in instructions)
            if(instruction.Code==Op.EmitUserEvent&&!userEvents.Contains(instruction.FalseNext))
                throw Error("GRAPH_USER_EVENT_TARGET",instruction.Node,"The selected named receiver must be a registered event in this graph.");
        // An event may share its continuation with another event; function bodies must be independent scopes.
        // Follow only flow edges here: calls and named sends use FalseNext as a separate entry, not an ordinary branch.
        var owners = Enumerable.Repeat(-2, instructions.Length).ToArray();
        void AssignScope(int entry, int owner)
        {
            // Authored depth is independent of the runtime stack; an explicit bounded worklist avoids
            // recursive compiler stack growth for long, valid but possibly over-budget authored paths.
            var pending=new Stack<int>();pending.Push(entry);
            while(pending.TryPop(out int index))
            {
                if(index<0)continue;
                if(owners[index]!=-2)
                {
                    if(owners[index]!=owner)
                        throw Error("GRAPH_FUNCTION_SCOPE",instructions[index].Node,"Function and event flow cannot share source nodes.");
                    continue;
                }
                owners[index]=owner;
                var instruction=instructions[index];
                if(owner==-1&&instruction.Code==Op.ReturnFunction||owner>=0&&instruction.Code!=Op.ReturnFunction&&instruction.Next<0)
                    throw Error("GRAPH_FUNCTION_SCOPE",instruction.Node,"Function paths must return; event paths must end.");
                if(instruction.Code is not (Op.CallFunction or Op.EmitUserEvent))pending.Push(instruction.FalseNext);
                pending.Push(instruction.Next);
            }
        }
        foreach (int entry in entries) AssignScope(entry, -1);
        foreach (int entry in functionEntryNodes) AssignScope(entry, entry);
        // A parameter slot is private to its declaring function. Binding sources/destinations belong to the caller scope.
        // Parameters are reset on every call; globals retain the existing graph-wide transaction semantics.
        for(int i=0;i<instructions.Length;i++)
        {
            var instruction=instructions[i];
            bool Available(int slot)=>!slotOwners.TryGetValue(slot,out var owner)||owner==owners[i];
            if(!Available(instruction.Slot)||!Available(instruction.OperandSlot)||
                !Available(instruction.SecondaryOperandSlot)||!Available(instruction.TertiaryOperandSlot)||
                instruction.FunctionBindings is { } bindings && (bindings.Inputs.Any(b=>!Available(b.SourceSlot))||
                    bindings.Outputs.Any(b=>!Available(b.DestinationSlot))))
                throw Error("GRAPH_FUNCTION_SCOPE",instruction.Node,"Parameter accessed outside its function.");
        }
        // Tri-colour DFS follows continuations, function targets and named receivers, rejecting cycles through any of them.
        // Explicit DFS frames keep compiler depth separate from the unchanged bounded runtime return stack.
        var colour = new byte[instructions.Length];
        void Visit(int entry)
        {
            var pending=new Stack<(int Index,bool Exit)>();pending.Push((entry,false));
            while(pending.TryPop(out var frame))
            {
                int index=frame.Index;
                if(index<0)continue;
                if(frame.Exit){colour[index]=2;continue;}
                if(colour[index]==2)continue;
                if(colour[index]==1)throw Error("GRAPH_CYCLE",instructions[index].Node,"Execution contains a cycle, recursive function call or named-event loop.");
                colour[index]=1;
                pending.Push((index,true));
                pending.Push((instructions[index].FalseNext,false));
                pending.Push((instructions[index].Next,false));
            }
        }
        foreach (int entry in entries) Visit(entry);
        foreach (int entry in functionEntryNodes) Visit(entry);
        for (int i = 0; i < owners.Length; i++)
            if (owners[i] == -2) throw Error("GRAPH_UNREACHABLE", instructions[i].Node, "Node is not reachable from an event or function.");
        // A terminal scene/outcome command can stop later host actions. For named events,
        // reject a source closure that may both send an event and stage an explicit terminal command.
        // The runtime also checks combined physical listeners, which share one transaction.
        if(instructions.Any(action=>action.Code==Op.EmitUserEvent))
        {
            foreach(int entry in entries)
            {
                var visited=new HashSet<int>();var pending=new Stack<int>();pending.Push(entry);
                Guid? emission=null,terminal=null;
                while(pending.TryPop(out int index))
                {
                    if(index<0||!visited.Add(index))continue;
                    var action=instructions[index];
                    if(action.Code==Op.EmitUserEvent)emission??=action.Node;
                    if(action.Code is Op.Win or Op.Lose or Op.ChangeScene)terminal??=action.Node;
                    if(emission.HasValue&&terminal.HasValue)
                        throw Error("GRAPH_USER_EVENT_TERMINAL",terminal,"Named event dispatch cannot share a source event with an explicit game end or scene transition.");
                    pending.Push(action.Next);pending.Push(action.FalseNext);
                }
            }
        }
        // Shared watches may schedule acyclic writes to other watched keys on the next tick.
        // Follow both flow arms and compiled function targets; callback writes are not statically knowable.
        if (timers.Any(t=>t.WatchKey is not null))
        {
            var dependencies=new Dictionary<string,Dictionary<string,Guid>>(StringComparer.Ordinal);
            foreach(var timer in timers)
                if(timer.WatchKey is string key)dependencies.TryAdd(key,new(StringComparer.Ordinal));
            foreach(var timer in timers)
            {
                if(timer.WatchKey is not string key)continue;
                var seen=new HashSet<int>();var pending=new Stack<int>();pending.Push(timer.Instruction);
                while(pending.TryPop(out int index))
                {
                    if(index<0||!seen.Add(index))continue;
                    var action=instructions[index];
                    if(action.Code==Op.SendBehaviourInt)
                        throw Error("GRAPH_SESSION_WATCH_CALLBACK",action.Node,"Shared key watches cannot send an unknown callback command.");
                    if((action.Code is Op.CommandSessionInt or Op.StoreSessionInt)&&action.Message is string destination&&dependencies.ContainsKey(destination))
                        dependencies[key].TryAdd(destination,action.Node);
                    pending.Push(action.Next);pending.Push(action.FalseNext);
                }
            }
            var keyColours=new Dictionary<string,byte>(StringComparer.Ordinal);
            void VisitKey(string key)
            {
                if(keyColours.GetValueOrDefault(key)==2)return;
                keyColours[key]=1;
                foreach(var edge in dependencies[key])
                {
                    if(keyColours.GetValueOrDefault(edge.Key)==1)
                        throw Error("GRAPH_SESSION_WATCH_CYCLE",edge.Value,"Shared key watch writes form a reactive cycle.");
                    VisitKey(edge.Key);
                }
                keyColours[key]=2;
            }
            foreach(string key in dependencies.Keys)VisitKey(key);
        }
        // Preserve the public graph-local variable map while letting optional debugger observations name function parameters precisely.
        var debugSlots = graph.Variables.Select(v => (v.Id, v.Name)).Concat(
            functions.Values.SelectMany(function => function.Inputs.Concat(function.Outputs)).Select(p => (p.Id, p.Name)))
            .ToDictionary(v => slots[v.Id], v => v);
        return new(graph.GraphId, instructions, graph.Variables.ToDictionary(v=>v.Id,v=>slots[v.Id]), values.ToArray(), start, triggers, exits, contactEntries, contactExits, contactEntries3D, contactExits3D,
            graph.Variables.ToDictionary(v => v.Id, v => v.Name), debugSlots, graph.Nodes.ToDictionary(n => n.Id, n => n.NodeTypeId), timers.ToArray(), FreezeKeys(keyDowns), FreezeKeys(keyUps), uiClicks, movementStart.ToArray(), movementStop.ToArray(), animationCompletions, markerEntries,behaviourEntries,inputOwners,inputOwnersValid);
    }
}
