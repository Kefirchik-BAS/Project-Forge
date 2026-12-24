using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private const float UnitsPerMetre = 50;
    private bool _physicsEnabled;
    private bool _driveX, _driveY;
    private SceneBox2D _playerShape;
    private ForgeTransform2D _playerPose = default!;
    private Avalonia.Vector _previousCenter;

    /// <summary>Read the selected dynamic body through the same ABI as the preview.</summary>
    internal BodyState PlayerBodyState()
    {
        var state = new BodyState { Size = (uint)Marshal.SizeOf<BodyState>() };
        ThrowIfFailed(ForgeNative.GetPhysicsBodyState2D(_engine, _world, _controlledEntity, ref state), "Forge_GetPhysicsBodyState2D");
        return state;
    }

    /// <summary>Drive only active axes. Stop each released axis once, then allow gravity and impacts.</summary>
    private void DriveBody()
    {
        if (!_physicsEnabled || _controlledEntity == 0) return;
        // The two groups are the configured keys and the corresponding arrow keys.
        int Down(int bit) => _hasFocus && (_keys & (17 << bit)) != 0 ? 1 : 0;
        int x = Down(3) - Down(1), y = Down(2) - Down(0);
        if (x == 0 && y == 0 && !_driveX && !_driveY) return;
        var state = PlayerBodyState();
        float speed = (float)(_movementSpeed / UnitsPerMetre / Math.Sqrt(Math.Max(1, x * x + y * y)));
        float vx = x != 0 || _driveX ? x * speed : state.X;
        float vy = y != 0 || _driveY ? y * speed : state.Y;
        ThrowIfFailed(ForgeNative.SetPhysicsVelocity2D(_engine, _world, _controlledEntity, vx, vy), "Forge_SetPhysicsVelocity2D");
        _driveX = x != 0;
        _driveY = y != 0;
    }

    /// <summary>Observe the solver pose without writing over it. Rebuild local trigger geometry only on rotation.</summary>
    private bool ObserveBody()
    {
        var pose = new ForgeAbiTransform2D { StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>() };
        ThrowIfFailed(ForgeNative.GetEntityTransform2D(_engine, _world, _controlledEntity, ref pose), "Forge_GetEntityTransform2D");
        var center = new Avalonia.Vector(pose.PositionX, pose.PositionY);
        if (_triggerZones.Length > 0 && pose.RotationDegrees != _playerPose.RotationDegrees)
        {
            _playerPose = _playerPose with { PositionX = 0, PositionY = 0, RotationDegrees = pose.RotationDegrees };
            _movingBox = _playerShape.Parts(_playerPose);
        }
        ObserveTriggers(_previousCenter, center);
        bool moving = center != _previousCenter;
        _previousCenter = center;
        return moving;
    }

    /// <summary>Enable gravity only for worlds that explicitly request dynamic simulation.</summary>
    private unsafe void EnablePhysics()
    {
        var config = new PhysicsConfig { Size = (uint)sizeof(PhysicsConfig), GravityY = 9.81f, Units = UnitsPerMetre };
        uint result = ForgeNative.EnablePhysics2D(_engine, _world, ref config);
        if (result == 16) throw new NotSupportedException(EditorLocalization.Get("PhysicsBuildRequired"));
        ThrowIfFailed(result, "Forge_EnablePhysics2D");
        _physicsEnabled = true;
    }

    /// <summary>Scale local geometry once. The native ECS supplies world position and rotation.</summary>
    private unsafe void AttachPhysics(ForgeSceneEntity entity, ulong handle, SceneBox2D shape, ForgeTransform2D transform)
    {
        var parts = shape.Parts(transform with { PositionX = 0, PositionY = 0, RotationDegrees = 0 });
        if (parts.Length is < 1 or > 4096 ||
            parts.Any(p => p.HalfX is < 0.5 or > 50000 || p.HalfY is < 0.5 or > 50000))
            throw new InvalidDataException(EditorLocalization.Format("PhysicsGeometry", entity.Name));
        var boxes = new PhysicsBox[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            boxes[i] = new PhysicsBox
            {
                X = (float)part.Center.X / UnitsPerMetre, Y = (float)part.Center.Y / UnitsPerMetre,
                HalfX = (float)part.HalfX / UnitsPerMetre, HalfY = (float)part.HalfY / UnitsPerMetre,
                Density = (float)shape.Density, Friction = (float)shape.Friction, Restitution = (float)shape.Bounce, Layer = (uint)(shape.Layer - 1), Mask = (uint)shape.CollidesWith
            };
        }
        var body = new PhysicsBody { Size = (uint)sizeof(PhysicsBody), Motion = shape.Dynamic ? 3u : 1u, GravityScale = (float)shape.Gravity };
        fixed (PhysicsBox* data = boxes)
            ThrowIfFailed(ForgeNative.AttachPhysicsBody2D(_engine, _world, handle, ref body, (IntPtr)data, (uint)boxes.Length),
                $"Forge_AttachPhysicsBody2D({entity.Name})");
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsConfig
{
    internal uint Size;
    internal float GravityX, GravityY, Units;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsBody
{
    internal uint Size, Motion, Flags;
    internal float VelocityX, VelocityY, AngularVelocity, GravityScale, LinearDamping, AngularDamping;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsBox
{
    internal float X, Y, HalfX, HalfY, Angle, Density, Friction, Restitution;
    internal uint Layer, Mask, Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BodyState
{
    internal uint Size;
    internal float X, Y, Angular, Mass;
}

internal static partial class ForgeNative
{
    /// <summary>Set velocity before stepping so that the solver retains contact response.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetPhysicsVelocity2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetPhysicsVelocity2D(ulong engine, ulong world, ulong entity, float x, float y);

    /// <summary>Read velocity and mass without changing the body.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetPhysicsBodyState2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetPhysicsBodyState2D(ulong engine, ulong world, ulong entity, ref BodyState state);

    /// <summary>Activates the ABI 1.5 fixed-step solver.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_EnablePhysics2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint EnablePhysics2D(ulong engine, ulong world, ref PhysicsConfig config);

    /// <summary>Copies the pinned box array into a native compound body.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_AttachPhysicsBody2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint AttachPhysicsBody2D(ulong engine, ulong world, ulong entity, ref PhysicsBody body, IntPtr boxes, uint count);
}
