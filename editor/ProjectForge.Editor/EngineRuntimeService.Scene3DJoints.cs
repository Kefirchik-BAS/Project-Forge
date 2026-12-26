using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid,(ulong Handle,DistanceJoint3DDescription Description)> _sceneDistanceJoints3D=new();
    private Dictionary<Guid,(ulong Handle,DistanceJoint3DDescription Description)> _authoredDistanceJoints3D=new();
    internal bool SupportsPhysics3DDistanceJoints=>NativeAbiMinor()>=29;

    /// <summary>Validate authored scene-local endpoints and register a unique, runtime-only token.</summary>
    internal bool TryCreateSceneJoint3D(in DistanceJoint3DDescription description,out Guid token)
    {
        token=default;
        if(_disposed||!SupportsPhysics3DDistanceJoints||!description.IsValid||_sceneDistanceJoints3D.Count+_authoredDistanceJoints3D.Count>=512||
            !TryResolveScene3DBody(description.First,out var first,out var a)||!TryResolveScene3DBody(description.Second,out var second,out var b)||
            a.Sensor||b.Sensor||(a.Motion!="dynamic"&&b.Motion!="dynamic"))return false;
        var native=ForgeAbiPhysics3DDistanceJointDesc.From(description,first,second);
        try
        {
            if(ForgeNative.CreatePhysicsDistanceJoint3D(_engine,_world3D,ref native,out var handle)!=0||handle==0)return false;
            try
            {
                var id=Guid.NewGuid();
                if(_sceneDistanceJoints3D.TryAdd(id,(handle,description))){token=id;return true;}
            }
            catch
            {
                _=ForgeNative.DestroyPhysicsJoint3D(_engine,_world3D,handle);throw;
            }
            _=ForgeNative.DestroyPhysicsJoint3D(_engine,_world3D,handle);return false;
        }
        catch(EntryPointNotFoundException){return false;}
    }

    /// <summary>Validate both native endpoints and the full sample before publishing real joint geometry.</summary>
    internal bool TryReadSceneJoint3D(Guid token,out DistanceJoint3DState state)
    {
        state=default;
        return _sceneDistanceJoints3D.TryGetValue(token,out var joint)&&TryReadSceneJoint3DSample(joint,out state);
    }

    /// <summary>Read authored links by owner UUID; SDK tokens cannot release these scene-owned constraints.</summary>
    internal bool TryReadAuthoredJoint3D(Guid owner,out DistanceJoint3DState state)
    {
        state=default;
        return _authoredDistanceJoints3D.TryGetValue(owner,out var joint)&&TryReadSceneJoint3DSample(joint,out state);
    }

    private bool TryReadSceneJoint3DSample((ulong Handle,DistanceJoint3DDescription Description) joint,out DistanceJoint3DState state)
    {
        state=default;
        if(_disposed||_world3D==0||!SupportsPhysics3DDistanceJoints||
            !TryResolveScene3DBody(joint.Description.First,out var first,out _)||!TryResolveScene3DBody(joint.Description.Second,out var second,out _))return false;
        var native=new ForgeAbiPhysics3DDistanceJointState{StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DDistanceJointState>()};
        try
        {
            if(ForgeNative.GetPhysicsDistanceJoint3D(_engine,_world3D,joint.Handle,ref native)!=0||
                native.StructSize!=Marshal.SizeOf<ForgeAbiPhysics3DDistanceJointState>()||native.Reserved!=0||native.First!=first||native.Second!=second||
                native.RestLength!=joint.Description.RestLength||native.Hertz!=joint.Description.Hertz||native.DampingRatio!=joint.Description.DampingRatio)return false;
            var sample=new DistanceJoint3DState(joint.Description.First,joint.Description.Second,
                new(native.AX,native.AY,native.AZ),new(native.BX,native.BY,native.BZ),native.RestLength,native.CurrentLength,native.Hertz,native.DampingRatio);
            if(!sample.IsValid)return false;
            state=sample;return true;
        }
        catch(EntryPointNotFoundException){return false;}
    }

    /// <summary>Release an exact runtime constraint while retaining its entities and body attachments.</summary>
    internal bool TryDestroySceneJoint3D(Guid token)
    {
        if(_disposed||_world3D==0||!SupportsPhysics3DDistanceJoints||!_sceneDistanceJoints3D.TryGetValue(token,out var joint))return false;
        try
        {
            if(ForgeNative.DestroyPhysicsJoint3D(_engine,_world3D,joint.Handle)!=0)return false;
            return _sceneDistanceJoints3D.Remove(token);
        }
        catch(EntryPointNotFoundException){return false;}
    }
}

/// <summary>ABI 1.29: 64-byte description in metres; never serialize a native handle.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DDistanceJointDesc
{
    internal uint StructSize,Reserved;
    internal ulong First,Second;
    internal float AX,AY,AZ,BX,BY,BZ,RestLength,Hertz,DampingRatio;
    internal uint Reserved2;
    internal static ForgeAbiPhysics3DDistanceJointDesc From(in DistanceJoint3DDescription d,ulong first,ulong second)=>new()
    {
        StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DDistanceJointDesc>(),First=first,Second=second,
        AX=d.AnchorFirst.X,AY=d.AnchorFirst.Y,AZ=d.AnchorFirst.Z,BX=d.AnchorSecond.X,BY=d.AnchorSecond.Y,BZ=d.AnchorSecond.Z,
        RestLength=d.RestLength,Hertz=d.Hertz,DampingRatio=d.DampingRatio
    };
}
/// <summary>ABI 1.29: complete 64-byte caller-owned constraint state.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DDistanceJointState
{
    internal uint StructSize,Reserved;
    internal ulong First,Second;
    internal float AX,AY,AZ,BX,BY,BZ,RestLength,CurrentLength,Hertz,DampingRatio;
}
internal static partial class ForgeNative
{
    [LibraryImport("forge_abi",EntryPoint="Forge_CreatePhysicsDistanceJoint3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint CreatePhysicsDistanceJoint3D(ulong engine,ulong world,ref ForgeAbiPhysics3DDistanceJointDesc description,out ulong joint);
    [LibraryImport("forge_abi",EntryPoint="Forge_GetPhysicsDistanceJoint3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint GetPhysicsDistanceJoint3D(ulong engine,ulong world,ulong joint,ref ForgeAbiPhysics3DDistanceJointState state);
    [LibraryImport("forge_abi",EntryPoint="Forge_DestroyPhysicsJoint3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint DestroyPhysicsJoint3D(ulong engine,ulong world,ulong joint);
}
