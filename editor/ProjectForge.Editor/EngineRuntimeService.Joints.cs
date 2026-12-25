using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid, (SceneDistanceJoint2D Description, ulong Handle, Guid Token)> _distanceJoints = new();
    private readonly Dictionary<Guid, Guid> _distanceJointOwners = new();

    private bool? _distanceJointAbiSupported;

    /// <summary>Check the native ABI before treating absence as a valid empty joint sample.</summary>
    private bool SupportsDistanceJointAbi()
    {
        if (_distanceJointAbiSupported is bool cached) return cached;
        var version = new JointAbiVersion { Size = (uint)Marshal.SizeOf<JointAbiVersion>() };
        try
        {
            _distanceJointAbiSupported = ForgeNative.GetJointApiVersion(ref version) == 0 &&
                version.Size == Marshal.SizeOf<JointAbiVersion>() && version.Major == 1 && version.Minor >= 10;
        }
        catch (EntryPointNotFoundException) { _distanceJointAbiSupported = false; }
        return _distanceJointAbiSupported == true;
    }

    /// <summary>Creates constraints after all live bodies exist, in scene order. Disabled endpoints suspend the joint.</summary>
    private void AttachDistanceJoints(ForgeSceneEntity[] entities)
    {
        var enabled = entities.Where(e => e.Enabled).Select(e => e.Id).ToHashSet();
        var handles = _entityHandles.ToDictionary(e => e.Key, e => e.Value);
        foreach (var entity in entities)
        {
            if (!enabled.Contains(entity.Id) || SceneDistanceJoint2D.Read(entity) is not { } joint ||
                !enabled.Contains(joint.Target)) continue;
            if (!_physicsEnabled) throw new NotSupportedException(EditorLocalization.Get("PhysicsBuildRequired"));
            try
            {
                ThrowIfFailed(CreateNativeJoint(handles[entity.Id], handles[joint.Target], joint, out ulong id),
                    $"Forge_CreatePhysicsDistanceJoint2D({entity.Name})");
                if (id == 0) throw new InvalidDataException(EditorLocalization.Get("JointInvalid"));
                RegisterJoint(entity.Id, joint, id);
            }
            catch (EntryPointNotFoundException) { throw new NotSupportedException(EditorLocalization.Get("JointAbiRequired")); }
        }
    }

    /// <summary>Common ABI descriptor for authored and temporary constraints.</summary>
    private uint CreateNativeJoint(ulong first, ulong second, in SceneDistanceJoint2D joint, out ulong handle)
    {
        var descriptor = new PhysicsDistanceJoint
        {
            Size = (uint)Marshal.SizeOf<PhysicsDistanceJoint>(),
            Flags = (joint.Spring ? 1u : 0u) | (joint.CollideConnected ? 2u : 0u),
            First = first, Second = second,
            AnchorX = joint.AnchorX, AnchorY = joint.AnchorY,
            TargetX = joint.TargetAnchorX, TargetY = joint.TargetAnchorY,
            Length = joint.Length, Hertz = (float)joint.Hertz, Damping = (float)joint.Damping
        };
        return ForgeNative.CreatePhysicsDistanceJoint2D(_engine, _world, ref descriptor, out handle);
    }

    /// <summary>Allocate an opaque managed lifetime token distinct from the native handle.</summary>
    private Guid RegisterJoint(Guid owner, in SceneDistanceJoint2D joint, ulong handle)
    {
        Guid token;
        do token = Guid.NewGuid(); while (_distanceJointOwners.ContainsKey(token));
        _distanceJoints.Add(owner, (joint, handle, token));
        _distanceJointOwners.Add(token, owner);
        return token;
    }

    /// <summary>Create one runtime-only constraint for a live owner, never replacing an existing one.</summary>
    private bool TryCreateRuntimeJoint(Guid owner, in SceneDistanceJoint2D joint, out Guid token)
    {
        token = default;
        if (_disposed || !_physicsEnabled || !joint.IsValid || owner == joint.Target ||
            _distanceJoints.Count >= SceneDistanceJoint2D.Limit || _distanceJoints.ContainsKey(owner) ||
            !_boxes.TryGetValue(owner, out var a) || !_boxes.TryGetValue(joint.Target, out var b) ||
            a.Shape.IsTrigger || b.Shape.IsTrigger ||
            !(a.Shape.Dynamic && !a.Shape.Moving || b.Shape.Dynamic && !b.Shape.Moving)) return false;
        ulong first = _entityHandles.FirstOrDefault(e => e.Key == owner).Value;
        Guid target = joint.Target;
        ulong second = _entityHandles.FirstOrDefault(e => e.Key == target).Value;
        if (first == 0 || second == 0) return false;
        try
        {
            if (CreateNativeJoint(first, second, joint, out ulong handle) != 0 || handle == 0) return false;
            token = RegisterJoint(owner, joint, handle);
            return true;
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Removes precisely the live constraint represented by the opaque token.</summary>
    private bool TryDestroyRuntimeJoint(Guid token)
    {
        if (_disposed || !_physicsEnabled || !_distanceJointOwners.TryGetValue(token, out var owner) ||
            !_distanceJoints.TryGetValue(owner, out var joint) || joint.Token != token) return false;
        try
        {
            if (ForgeNative.DestroyPhysicsJoint2D(_engine, _world, joint.Handle) != 0) return false;
            _distanceJoints.Remove(owner);
            _distanceJointOwners.Remove(token);
            return true;
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    /// <summary>Enumerates live joint geometry from the current snapshot and reports solver distance.</summary>
    internal IEnumerable<(Avalonia.Point Start, Avalonia.Point End, bool Spring, double RestLength, double Length)> PreviewJoints(IReadOnlyList<RuntimeEntitySnapshot> snapshot)
    {
        if (_disposed || !_physicsEnabled || _distanceJoints.Count == 0) yield break;
        var entities = snapshot.ToDictionary(e => e.Id);
        foreach (var (owner, entry) in _distanceJoints)
        {
            var j = entry.Description;
            if (!entities.TryGetValue(owner, out var a) || !entities.TryGetValue(j.Target, out var b) ||
                !TryReadDistanceJoint(owner, out double rest, out double length)) continue;
            yield return (DistanceJointWindow.Anchor(a.Transform, j.AnchorX, j.AnchorY),
                DistanceJointWindow.Anchor(b.Transform, j.TargetAnchorX, j.TargetAnchorY), j.Spring, rest, length);
        }
    }

    /// <summary>Read the current solver length, never an editor approximation. Handles do not escape the service.</summary>
    internal bool TryReadDistanceJoint(Guid owner, out double rest, out double length)
    {
        rest = length = 0;
        if (_disposed || !_physicsEnabled || !_distanceJoints.TryGetValue(owner,out var joint)) return false;
        var state = new PhysicsDistanceJointState { Size = (uint)Marshal.SizeOf<PhysicsDistanceJointState>() };
        try
        {
            if (ForgeNative.GetPhysicsDistanceJoint2D(_engine,_world,joint.Handle,ref state) != 0 ||
                state.Size != Marshal.SizeOf<PhysicsDistanceJointState>() ||
                state.Flags != ((joint.Description.Spring ? 1u : 0u) | (joint.Description.CollideConnected ? 2u : 0u)) ||
                state.First != _entityHandles.FirstOrDefault(e => e.Key == owner).Value ||
                state.Second != _entityHandles.FirstOrDefault(e => e.Key == joint.Description.Target).Value ||
                !double.IsFinite(state.Rest) || !double.IsFinite(state.Current) || state.Rest <= 0 || state.Current < 0) return false;
            rest = state.Rest; length = state.Current;
            return true;
        }
        catch (EntryPointNotFoundException) { return false; }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct JointAbiVersion
{
    public uint Size, Major, Minor, EngineMajor, EngineMinor, EnginePatch;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsDistanceJoint
{
    public uint Size, Flags;
    public ulong First, Second;
    public double AnchorX, AnchorY, TargetX, TargetY, Length;
    public float Hertz, Damping;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PhysicsDistanceJointState
{
    public uint Size, Flags;
    public ulong First, Second;
    public double Rest, Current;
}

internal static partial class ForgeNative
{
    /// <summary>Queries the native ABI version without advancing the simulation.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetApiVersion")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetJointApiVersion(ref JointAbiVersion version);

    /// <summary>Creates an authored distance joint with ABI 1.10.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreatePhysicsDistanceJoint2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreatePhysicsDistanceJoint2D(ulong engine, ulong world, ref PhysicsDistanceJoint description, out ulong joint);
    /// <summary>Destroys the exact native constraint.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyPhysicsJoint2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyPhysicsJoint2D(ulong engine, ulong world, ulong joint);

    /// <summary>Reads actual native constraint length.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetPhysicsDistanceJoint2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetPhysicsDistanceJoint2D(ulong engine, ulong world, ulong joint, ref PhysicsDistanceJointState state);
}
