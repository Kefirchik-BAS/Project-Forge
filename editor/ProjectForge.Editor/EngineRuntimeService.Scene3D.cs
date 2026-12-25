using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    // Scene 3D UUIDs occupy their own namespace. A second World under the same native Engine
    // preserves that identity even if a 2D entity has the same UUID.
    private ulong _world3D;
    private Dictionary<Guid, ulong> _scene3DHandles = new();
    private ScenePrimitive3D[] _scene3DSnapshot = [];

    internal int NativeScene3DCount => _scene3DHandles.Count;
    internal bool SupportsNativeScene3D => NativeAbiMinor() >= 16;

    /// <summary>Stage native poses independently of the 2D World, then replace the previous scene atomically.</summary>
    internal void ConfigureScene3D(ScenePrimitive3D[] items)
    {
        ThrowIfDisposed();
        var snapshot = items.ToArray();
        if (snapshot.Length > ScenePrimitives3D.Limit || snapshot.Any(p => !p.IsValid) ||
            snapshot.Select(p => p.Id).Distinct().Count() != snapshot.Length)
            throw new InvalidDataException("Invalid 3D scene pose collection.");
        // Older engines retain the existing static 3D rendering path and never load 1.16 symbols.
        if (!SupportsNativeScene3D || !snapshot.Any(p => p.Enabled))
        {
            ReleaseWorld3D();
            _scene3DSnapshot = snapshot;
            return;
        }

        ulong staged = 0;
        var handles = new Dictionary<Guid, ulong>();
        try
        {
            var config = new ForgeWorldConfig
            {
                StructSize = (uint)Marshal.SizeOf<ForgeWorldConfig>(), WorldKind = 2,
                FixedDeltaSeconds = 1.0/60, MaxSubsteps = 5, TimeScale = 1
            };
            ThrowIfFailed(ForgeNative.CreateWorld(_engine, ref config, out staged), "Forge_CreateWorld(3D)");
            foreach (var item in snapshot.Where(p => p.Enabled))
            {
                var pose = ForgeAbiTransform3D.From(item);
                var uuid = Convert.FromHexString(item.Id.ToString("N"));
                var pointer = Marshal.AllocHGlobal(16);
                try
                {
                    Marshal.Copy(uuid, 0, pointer, 16);
                    ThrowIfFailed(ForgeNative.CreateEntity3D(_engine, staged, pointer, ref pose, out ulong handle),
                        $"Forge_CreateEntity3D({item.Id})");
                    handles.Add(item.Id, handle);
                }
                finally { Marshal.FreeHGlobal(pointer); }
            }
            if (_behaviourPaused)
                ThrowIfFailed(ForgeNative.SetWorldPaused(_engine, staged, 1), "Forge_SetWorldPaused(3D)");
            ReleaseWorld3D();
            _world3D = staged;
            _scene3DHandles = handles;
            _scene3DSnapshot = snapshot;
            staged = 0;
        }
        finally
        {
            if (staged != 0) _ = ForgeNative.DestroyWorld(_engine, staged);
        }
    }

    /// <summary>Read live 3D poses, returning the same snapshot object if no value changed.</summary>
    internal ScenePrimitive3D[] CaptureScene3D()
    {
        ThrowIfDisposed();
        if (_world3D == 0) return _scene3DSnapshot;
        ScenePrimitive3D[]? changed = null;
        for (int i = 0; i < _scene3DSnapshot.Length; i++)
        {
            var item = _scene3DSnapshot[i];
            if (!_scene3DHandles.TryGetValue(item.Id, out ulong handle)) continue;
            var pose = new ForgeAbiTransform3D { StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform3D>() };
            ThrowIfFailed(ForgeNative.GetEntityTransform3D(_engine, _world3D, handle, ref pose),
                $"Forge_GetEntityTransform3D({item.Id})");
            var current = pose.ApplyTo(item);
            if (current == item) continue;
            changed ??= _scene3DSnapshot.ToArray();
            changed[i] = current;
        }
        if (changed is not null) _scene3DSnapshot = changed;
        return _scene3DSnapshot;
    }

    /// <summary>Change only a live enabled instance's native pose; the imported mesh, tint and authored data stay unchanged.</summary>
    internal bool TrySetScene3DPose(Guid id, Vector3 position, Vector3 rotation, Vector3 scale)
    {
        ThrowIfDisposed();
        if (!_scene3DHandles.TryGetValue(id, out ulong handle)) return false;
        var candidate = _scene3DSnapshot.Single(p => p.Id == id) with
        { Position = position, Rotation = rotation, Scale = scale };
        if (!candidate.IsValid) return false;
        var pose = ForgeAbiTransform3D.From(candidate);
        ThrowIfFailed(ForgeNative.SetEntityTransform3D(_engine, _world3D, handle, ref pose),
            $"Forge_SetEntityTransform3D({id})");
        return true;
    }

    /// <summary>Advance the separate World with the same bounded input delta as the 2D World.</summary>
    private void AdvanceWorld3D(double delta, uint expectedSteps)
    {
        if (_world3D == 0) return;
        var result = new ForgeUpdateResult { StructSize = (uint)Marshal.SizeOf<ForgeUpdateResult>() };
        ThrowIfFailed(ForgeNative.UpdateWorld(_engine, _world3D, delta, ref result), "Forge_UpdateWorld(3D)");
        if (result.StepsExecuted != expectedSteps)
            throw new InvalidOperationException("2D and 3D World fixed steps are out of sync.");
        AdvanceScene3DRotation(result.StepsExecuted);
    }

    /// <summary>Pause/resume the 3D World with its runtime peer.</summary>
    private void PauseWorld3D(bool paused)
    {
        if (_world3D != 0)
            ThrowIfFailed(ForgeNative.SetWorldPaused(_engine, _world3D, paused ? (byte)1 : (byte)0), "Forge_SetWorldPaused(3D)");
    }

    /// <summary>Advance exactly one fixed 3D step when the preview is stepped.</summary>
    private void StepWorld3D()
    {
        if (_world3D == 0) return;
        ThrowIfFailed(ForgeNative.StepWorld(_engine, _world3D), "Forge_StepWorld(3D)");
        AdvanceScene3DRotation(1);
    }

    /// <summary>Integrate authored Euler rates only on executed simulation ticks, in live native poses.</summary>
    private void AdvanceScene3DRotation(uint steps)
    {
        if (steps == 0 || GameEnded || PendingScene is not null ||
            !_scene3DSnapshot.Any(p => p.Enabled && p.AngularVelocity != Vector3.Zero)) return;
        foreach (var item in CaptureScene3D())
        {
            if (!item.Enabled || item.AngularVelocity == Vector3.Zero) continue;
            var rotation = item.Rotation + item.AngularVelocity * (steps / 60f);
            // Keep each angle in the supported finite range; signed remainder represents the same pose.
            rotation = new(rotation.X % 360, rotation.Y % 360, rotation.Z % 360);
            _ = TrySetScene3DPose(item.Id, item.Position, rotation, item.Scale);
        }
    }

    /// <summary>Release the runtime-owned 3D World and every native entity, independent of the 2D World.</summary>
    private void ReleaseWorld3D()
    {
        if (_world3D != 0 && _engine != 0) _ = ForgeNative.DestroyWorld(_engine, _world3D);
        _world3D = 0;
        _scene3DHandles.Clear();
        _scene3DSnapshot = [];
    }
}

/// <summary>ABI 1.16, 80-byte caller-owned transform, matching authoring coordinate and Euler conventions.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiTransform3D
{
    internal uint StructSize, Reserved;
    internal double X, Y, Z, RotationX, RotationY, RotationZ, ScaleX, ScaleY, ScaleZ;

    /// <summary>Convert authored float vectors to the native double representation without changing precision.</summary>
    internal static ForgeAbiTransform3D From(ScenePrimitive3D item) => new()
    {
        StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform3D>(),
        X = item.Position.X, Y = item.Position.Y, Z = item.Position.Z,
        RotationX = item.Rotation.X, RotationY = item.Rotation.Y, RotationZ = item.Rotation.Z,
        ScaleX = item.Scale.X, ScaleY = item.Scale.Y, ScaleZ = item.Scale.Z
    };

    /// <summary>Copy back only the native pose, preserving all authored presentation metadata.</summary>
    internal ScenePrimitive3D ApplyTo(ScenePrimitive3D item)
    {
        var result = item with { Position = new((float)X,(float)Y,(float)Z),
            Rotation = new((float)RotationX,(float)RotationY,(float)RotationZ),
            Scale = new((float)ScaleX,(float)ScaleY,(float)ScaleZ) };
        if (StructSize != Marshal.SizeOf<ForgeAbiTransform3D>() || Reserved != 0 || !result.IsValid)
            throw new InvalidDataException("Invalid native Transform3D response.");
        return result;
    }
}

internal static partial class ForgeNative
{
    /// <summary>Create one explicit 3D entity in a native World using a borrowed UUID and pose.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateEntity3D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateEntity3D(ulong engine,ulong world,IntPtr uuid,ref ForgeAbiTransform3D pose,out ulong entity);

    /// <summary>Read a 3D pose into a caller-owned, versioned value.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntityTransform3D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntityTransform3D(ulong engine,ulong world,ulong entity,ref ForgeAbiTransform3D pose);

    /// <summary>Replace an existing native 3D pose at a World safe point.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetEntityTransform3D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetEntityTransform3D(ulong engine,ulong world,ulong entity,ref ForgeAbiTransform3D pose);
}
