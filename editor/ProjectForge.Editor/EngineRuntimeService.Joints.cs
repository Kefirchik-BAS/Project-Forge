using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid, (SceneDistanceJoint2D Description, ulong Handle)> _distanceJoints = new();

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
            var descriptor = new PhysicsDistanceJoint
            {
                Size = (uint)Marshal.SizeOf<PhysicsDistanceJoint>(),
                Flags = (joint.Spring ? 1u : 0u) | (joint.CollideConnected ? 2u : 0u),
                First = handles[entity.Id], Second = handles[joint.Target],
                AnchorX = joint.AnchorX, AnchorY = joint.AnchorY,
                TargetX = joint.TargetAnchorX, TargetY = joint.TargetAnchorY,
                Length = joint.Length, Hertz = (float)joint.Hertz, Damping = (float)joint.Damping
            };
            try
            {
                ThrowIfFailed(ForgeNative.CreatePhysicsDistanceJoint2D(_engine,_world,ref descriptor,out ulong id),
                    $"Forge_CreatePhysicsDistanceJoint2D({entity.Name})");
                if (id == 0) throw new InvalidDataException(EditorLocalization.Get("JointInvalid"));
                _distanceJoints.Add(entity.Id,(joint,id));
            }
            catch (EntryPointNotFoundException) { throw new NotSupportedException(EditorLocalization.Get("JointAbiRequired")); }
        }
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
    /// <summary>Creates an authored distance joint with ABI 1.10.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreatePhysicsDistanceJoint2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreatePhysicsDistanceJoint2D(ulong engine, ulong world, ref PhysicsDistanceJoint description, out ulong joint);
    /// <summary>Reads actual native constraint length.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetPhysicsDistanceJoint2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetPhysicsDistanceJoint2D(ulong engine, ulong world, ulong joint, ref PhysicsDistanceJointState state);
}
