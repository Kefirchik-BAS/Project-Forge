using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private const float UnitsPerMetre = 50;
    private bool _physicsEnabled;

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
                Density = 1, Friction = 0.4f, Layer = (uint)(shape.Layer - 1), Mask = (uint)shape.CollidesWith
            };
        }
        var body = new PhysicsBody { Size = (uint)sizeof(PhysicsBody), Motion = shape.Dynamic ? 3u : 1u, GravityScale = 1 };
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

internal static partial class ForgeNative
{
    /// <summary>Activates the ABI 1.5 fixed-step solver.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_EnablePhysics2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint EnablePhysics2D(ulong engine, ulong world, ref PhysicsConfig config);

    /// <summary>Copies the pinned box array into a native compound body.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_AttachPhysicsBody2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint AttachPhysicsBody2D(ulong engine, ulong world, ulong entity, ref PhysicsBody body, IntPtr boxes, uint count);
}
