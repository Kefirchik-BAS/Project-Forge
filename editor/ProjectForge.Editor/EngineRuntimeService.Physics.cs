using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private const float UnitsPerMetre = 50;
    private bool _physicsEnabled;
    private bool _driveX, _driveY;
    private bool _jumpHeld, _jumpQueued;
    private WorldBox[] _oneWay = [];
    private CollisionIndex? _oneWayIndex;
    private int _bufferTicks, _graceTicks, _dropTicks;
    internal bool PlatformControls => CanJump2D && _playerShape.Platformer;
    internal bool CanJump => CanJump2D||CanJump3D;
    private bool CanJump2D => _physicsEnabled && _controlledEntity != 0 && _playerShape.Gravity != 0;

    /// <summary>Latch one impulse per press, including a tap between updates.</summary>
    internal void SetJumpKey(bool down)
    {
        if (down && !_jumpHeld && _hasFocus && CanJump2D)
        {
            _jumpQueued = true;
            _bufferTicks = PlatformControls ? 7 : 1;
        }
        if(down&&!_jumpHeld&&_hasFocus&&CanJump3D)_jump3DQueued=true;
        _jumpHeld = down;
    }

    /// <summary>Probe static solids along gravity from slightly above contact to tolerate solver slop.</summary>
    private bool HasFooting(int direction, WorldBox[] obstacles, CollisionIndex? index)
    {
        var up = new Avalonia.Vector(0, -direction);
        var start = _previousCenter + up;
        var travel = up * -2.5;
        foreach (var piece in _movingBox)
        {
            if (index != null)
            {
                double time = 1;
                Avalonia.Vector normal = default;
                index.FindHit(piece, start, travel, ref time, ref normal);
                if (time < 1 && Math.Abs(normal.Y) >= 0.6) return true;
            }
            else foreach (var wall in obstacles)
                if (piece.Sweep(wall, start, travel, out _, out var axis) && Math.Abs(axis.Y) >= 0.6) return true;
        }
        return false;
    }

    /// <summary>Scale impulse by mass for a consistent launch speed in either gravity direction.</summary>
    private void TryJump()
    {
        int direction = Math.Sign(_playerShape.Gravity);
        var state = PlayerBodyState();
        if (direction == 0) return;
        bool onShelf = direction > 0 && _dropTicks == 0 && state.Y >= -0.1f && HasFooting(1, _oneWay, _oneWayIndex);
        if (PlatformControls && onShelf && (_keys & (17 << 2)) != 0)
        {
            ThrowIfFailed(ForgeNative.DropThrough2D(_engine, _world, _controlledEntity), "Forge_DropThrough2D");
            _dropTicks = 8;
            _jumpQueued = false;
            _graceTicks = _bufferTicks = 0;
            return;
        }
        if (_graceTicks == 0 && !onShelf &&
            !(direction * state.Y >= -0.1f && HasFooting(direction, _obstacles, _collisionIndex)) &&
            !PlatformFooting(direction, state.Y)) return;
        _jumpQueued = false;
        _graceTicks = _bufferTicks = 0;
        float impulse = state.Mass * (-direction * (float)_playerShape.JumpSpeed - state.Y);
        ThrowIfFailed(ForgeNative.ApplyPhysicsImpulse2D(_engine, _world, _controlledEntity, 0, impulse),
            "Forge_ApplyPhysicsImpulse2D");
        _driveY = false;
    }
    private SceneBox2D _playerShape;
    private ForgeTransform2D _playerPose = default!;
    private Avalonia.Vector _previousCenter;

    /// <summary>Return geometry at the live ECS pose, reusing cached static shapes.</summary>
    internal (SceneBox2D Shape, WorldBox[] Parts)? PreviewGeometry(RuntimeEntitySnapshot item)
    {
        if (!_boxes.TryGetValue(item.Id, out var box)) return null;
        if (_physicsEnabled ? !box.Shape.Dynamic && !box.Shape.Moving : item.Id != _controlledId) return box;
        return (box.Shape, box.Shape.Parts(item.Transform));
    }

    /// <summary>Read a valid native body sample without waking it; no mutable solver state escapes.</summary>
    private bool TryReadPhysicsState(ulong handle,out BodyState state)
    {
        state = new BodyState { Size=(uint)Marshal.SizeOf<BodyState>() };
        return !_disposed && _physicsEnabled && handle!=0 &&
            ForgeNative.GetPhysicsBodyState2D(_engine,_world,handle,ref state)==0 &&
            float.IsFinite(state.X) && float.IsFinite(state.Y) && float.IsFinite(state.Angular) &&
            float.IsFinite(state.Mass) && state.Mass>=0;
    }

    /// <summary>Read up to 128 live dynamic-body velocities in stable scene order; never approximate or wake the solver.</summary>
    internal IEnumerable<(Guid Id, string Name, Avalonia.Point Position, Avalonia.Vector Velocity, double Angular)> PreviewMotion(
        IReadOnlyList<RuntimeEntitySnapshot> snapshot)
    {
        if (_disposed || !_physicsEnabled) yield break;
        var poses = snapshot.ToDictionary(e => e.Id);
        int count = 0;
        foreach (var (id, handle, name) in _entityHandles)
        {
            if (!_boxes.TryGetValue(id, out var box) || !box.Shape.Dynamic || box.Shape.IsTrigger ||
                !poses.TryGetValue(id, out var item)) continue;
            if (++count > 128) yield break;
            if (!TryReadPhysicsState(handle,out var state)) continue;
            yield return (id, name, new Avalonia.Point(item.Transform.PositionX,item.Transform.PositionY),
                new Avalonia.Vector(state.X,state.Y),state.Angular);
        }
    }

    /// <summary>Read diagnostics without waking a body or changing the input snapshot.</summary>
    internal string BodyDiagnostics()
    {
        if (!_physicsEnabled || _controlledEntity == 0) return "";
        var state = PlayerBodyState();
        return EditorLocalization.Format("BodyStats", state.Mass, state.X, state.Y);
    }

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
        if (_jumpQueued) TryJump();
        // The two groups are the configured keys and the corresponding arrow keys.
        int Down(int bit) => _hasFocus && (_keys & (17 << bit)) != 0 ? 1 : 0;
        int x = Down(3) - Down(1), y = PlatformControls ? 0 : Down(2) - Down(0);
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
        if (pose.RotationDegrees != _playerPose.RotationDegrees)
        {
            _playerPose = _playerPose with { PositionX = 0, PositionY = 0, RotationDegrees = pose.RotationDegrees };
            _movingBox = _playerShape.Parts(_playerPose);
        }
        ObserveTriggers(_previousCenter, center);
        bool moving = center != _previousCenter;
        _previousCenter = center;
        // Count simulation ticks only: pauses and render-only frames must not expire input.
        if (_bufferTicks > 0 && --_bufferTicks == 0) _jumpQueued = false;
        if (_dropTicks > 0) _dropTicks--;
        if (PlatformControls)
        {
            int sign = Math.Sign(_playerShape.Gravity);
            var vy = PlayerBodyState().Y;
            if (sign * vy >= -0.1f && (HasFooting(sign, _obstacles, _collisionIndex) ||
                (sign > 0 && _dropTicks == 0 && HasFooting(1, _oneWay, _oneWayIndex))))
                _graceTicks = 5;
            else if (_graceTicks > 0) _graceTicks--;
        }
        return moving;
    }

    /// <summary>Queries the bounded native snapshot without exposing native pointers to managed code.</summary>
    private bool TryReadPhysicsContactHandles(ulong handle, out ulong[] contacts) =>
        TryReadPhysicsNeighborHandles(handle, false, out contacts);

    /// <summary>Reads the native sensor's latest visitor snapshot, independent of legacy gameplay triggers.</summary>
    private bool TryReadPhysicsSensorHandles(ulong handle, out ulong[] contacts) =>
        TryReadPhysicsNeighborHandles(handle, true, out contacts);

    /// <summary>Read the additive native ABI with a checked bounded two-call buffer.</summary>
    private unsafe bool TryReadPhysicsNeighborHandles(ulong handle, bool sensor, out ulong[] contacts)
    {
        contacts = [];
        if (!_physicsEnabled || handle == 0) return false;
        try
        {
            const uint BufferTooSmall = 6;
            uint Read(IntPtr buffer, uint capacity, out uint count) => sensor
                ? ForgeNative.GetPhysicsSensorOverlaps2D(_engine, _world, handle, buffer, capacity, out count)
                : ForgeNative.GetPhysicsContacts2D(_engine, _world, handle, buffer, capacity, out count);
            uint status = Read(IntPtr.Zero, 0, out uint count);
            if (status == 0) return count == 0;
            if (status != BufferTooSmall || count is 0 or > 4096) return false;
            var native = new ulong[count];
            fixed (ulong* ptr = native)
                if (Read((IntPtr)ptr, count, out uint actual) != 0 ||
                    actual != count) return false;
            contacts = native;
            return true;
        }
        // Older compatible native libraries do not necessarily provide this additive export.
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Use the actual native solver segment query; no fallback to editor boxes.</summary>
    private bool TryReadPhysicsRay(in Raycast2DQuery query, ulong ignore, out PhysicsRayHit hit)
    {
        hit = default;
        if (!_physicsEnabled || !query.IsValid) return false;
        var native = new PhysicsRay
        {
            Size = (uint)Marshal.SizeOf<PhysicsRay>(), Layer = (uint)(query.Layer - 1),
            Mask = (uint)query.Mask, Flags = query.IncludeSensors ? 1u : 0u, Ignore = ignore,
            StartX = query.StartX, StartY = query.StartY, EndX = query.EndX, EndY = query.EndY
        };
        var result = new PhysicsRayHit { Size = (uint)Marshal.SizeOf<PhysicsRayHit>() };
        try
        {
            if (ForgeNative.RaycastPhysics2D(_engine, _world, ref native, ref result) != 0 ||
                result.Size != Marshal.SizeOf<PhysicsRayHit>() || result.Hit > 1 || result.Reserved != 0 ||
                (result.Hit == 0 ? result.Entity != 0 || result.X != 0 || result.Y != 0 ||
                    result.NormalX != 0 || result.NormalY != 0 || result.Fraction != 0 : result.Entity == 0))
                return false;
            hit = result;
            return true;
        }
        // Older compatible native libraries do not provide this additive export.
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Read the live native area query via a bounded two-call buffer.</summary>
    private unsafe bool TryReadPhysicsArea(in OverlapArea2DQuery query, ulong ignore, out ulong[] entities)
    {
        entities = [];
        if (!_physicsEnabled || !query.IsValid) return false;
        var native = new PhysicsArea
        {
            Size = (uint)Marshal.SizeOf<PhysicsArea>(), Layer = (uint)(query.Layer - 1),
            Mask = (uint)query.Mask, Flags = query.IncludeSensors ? 1u : 0u, Ignore = ignore,
            CenterX = query.CenterX, CenterY = query.CenterY, HalfExtentX = query.HalfExtentX,
            HalfExtentY = query.HalfExtentY, Angle = query.AngleRadians
        };
        try
        {
            const uint BufferTooSmall = 6;
            uint status = ForgeNative.OverlapPhysicsArea2D(_engine, _world, ref native, IntPtr.Zero, 0, out uint count);
            if (status == 0) return count == 0;
            if (status != BufferTooSmall || count is 0 or > 4096) return false;
            var handles = new ulong[count];
            fixed (ulong* ptr = handles)
                if (ForgeNative.OverlapPhysicsArea2D(_engine, _world, ref native, (IntPtr)ptr, count, out uint actual) != 0 ||
                    actual != count) return false;
            // Native promises numerically sorted unique handles; reject malformed snapshots.
            for (int i = 0; i < handles.Length; i++)
                if (handles[i] == 0 || (i != 0 && handles[i - 1] >= handles[i])) return false;
            entities = handles;
            return true;
        }
        catch (EntryPointNotFoundException) { return false; }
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
        if (shape.OneWay && transform.RotationDegrees % 360 != 0)
            throw new InvalidDataException(EditorLocalization.Get("OneWayHelp"));
        var parts = shape.Parts(transform with { PositionX = 0, PositionY = 0, RotationDegrees = 0 });
        if (parts.Length is < 1 or > 4096 ||
            parts.Any(p => p.HalfX is < 0.5 or > 50000 || p.HalfY is < 0.5 or > 50000))
        {
            // Existing narrow/oversized legacy gameplay trigger volumes remain valid. Native readback
            // is unavailable for those shapes, rather than changing the scene or blocking F5.
            if (shape.IsTrigger) return;
            throw new InvalidDataException(EditorLocalization.Format("PhysicsGeometry", entity.Name));
        }
        var boxes = new PhysicsBox[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            boxes[i] = new PhysicsBox
            {
                X = (float)part.Center.X / UnitsPerMetre, Y = (float)part.Center.Y / UnitsPerMetre,
                HalfX = (float)part.HalfX / UnitsPerMetre, HalfY = (float)part.HalfY / UnitsPerMetre,
                Flags = shape.IsTrigger ? 1u : shape.OneWay ? 2u : 0u,
                Density = (float)shape.Density, Friction = (float)shape.Friction, Restitution = (float)shape.Bounce, Layer = (uint)(shape.Layer - 1), Mask = (uint)shape.CollidesWith
            };
        }
        var body = new PhysicsBody { Size = (uint)sizeof(PhysicsBody), Motion = shape.Moving ? 2u : shape.Dynamic ? 3u : 1u, Flags = shape.FixedRotation ? 1u : 0u, GravityScale = (float)shape.Gravity,
            VelocityX = (float)shape.InitialVelocityX / UnitsPerMetre,
            VelocityY = (float)shape.InitialVelocityY / UnitsPerMetre,
            AngularVelocity = (float)(shape.InitialAngularVelocity * Math.PI / 180),
            LinearDamping = (float)shape.LinearDamping, AngularDamping = (float)shape.AngularDamping };
        fixed (PhysicsBox* data = boxes)
        {
            uint result = ForgeNative.AttachPhysicsBody2D(_engine, _world, handle, ref body, (IntPtr)data, (uint)boxes.Length);
            // An authored legacy trigger may exceed other native geometry bounds as well.
            // Keep its existing gameplay behavior when the optional sensor cannot be represented.
            if (shape.IsTrigger && result == 1) return; // FORGE_INVALID_ARGUMENT
            ThrowIfFailed(result, $"Forge_AttachPhysicsBody2D({entity.Name})");
        }
        if (shape.Moving)
            _platforms.Add(entity.Id, new Platform(handle, shape, transform, (int)Math.Round(shape.TravelSeconds * 60)));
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

/// <summary>ABI 1.8 fixed-layout finite segment, in world units.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsRay
{
    internal uint Size, Layer, Mask, Flags;
    internal ulong Ignore;
    internal double StartX, StartY, EndX, EndY;
}

/// <summary>ABI 1.8 nearest intersection; no native pointer or reference escapes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsRayHit
{
    internal uint Size, Hit;
    internal ulong Entity;
    internal double X, Y;
    internal float NormalX, NormalY, Fraction;
    internal uint Reserved;
}

/// <summary>ABI 1.9 oriented rectangle geometry in world units, angle in radians.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsArea
{
    internal uint Size, Layer, Mask, Flags;
    internal ulong Ignore;
    internal double CenterX, CenterY, HalfExtentX, HalfExtentY, Angle;
}

internal static partial class ForgeNative
{
    /// <summary>Reads unique sorted native handles intersecting the live oriented rectangle.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_OverlapPhysicsArea2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint OverlapPhysicsArea2D(ulong engine, ulong world, ref PhysicsArea query,
        IntPtr buffer, uint capacity, out uint required);

    /// <summary>Queries the native solver's current geometry without stepping or mutating the world.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_RaycastPhysics2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint RaycastPhysics2D(ulong engine, ulong world, ref PhysicsRay query, ref PhysicsRayHit hit);

    /// <summary>Request a brief per-body bypass of one-way supports.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DropThrough2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DropThrough2D(ulong engine, ulong world, ulong entity);

    /// <summary>Apply a single impulse at the body center.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_ApplyPhysicsImpulse2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ApplyPhysicsImpulse2D(ulong engine, ulong world, ulong entity, float x, float y);

    /// <summary>Set velocity before stepping so that the solver retains contact response.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetPhysicsVelocity2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetPhysicsVelocity2D(ulong engine, ulong world, ulong entity, float x, float y);

    /// <summary>ABI 1.11: set angular rate of a live unlocked dynamic body.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetPhysicsAngularVelocity2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetPhysicsAngularVelocity2D(ulong engine, ulong world, ulong entity, float value);

    /// <summary>ABI 1.11: apply an angular impulse at a safe simulation point.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_ApplyPhysicsAngularImpulse2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ApplyPhysicsAngularImpulse2D(ulong engine, ulong world, ulong entity, float value);

    /// <summary>Read velocity and mass without changing the body.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetPhysicsBodyState2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetPhysicsBodyState2D(ulong engine, ulong world, ulong entity, ref BodyState state);

    /// <summary>Copies the ABI 1.6 contact handles, never native pointers.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetPhysicsContacts2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetPhysicsContacts2D(ulong engine, ulong world, ulong entity, IntPtr buffer, uint capacity, out uint required);

    /// <summary>Copies ABI 1.7 sensor visitors, not legacy trigger or AABB tests.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetPhysicsSensorOverlaps2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetPhysicsSensorOverlaps2D(ulong engine, ulong world, ulong sensor, IntPtr buffer, uint capacity, out uint required);

    /// <summary>Activates the ABI 1.5 fixed-step solver.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_EnablePhysics2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint EnablePhysics2D(ulong engine, ulong world, ref PhysicsConfig config);

    /// <summary>Copies the pinned box array into a native compound body.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_AttachPhysicsBody2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint AttachPhysicsBody2D(ulong engine, ulong world, ulong entity, ref PhysicsBody body, IntPtr boxes, uint count);
}
