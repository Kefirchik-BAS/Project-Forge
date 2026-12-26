using ProjectForge.GameSdk;
using ProjectForge.ManagedRuntime;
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
    private SceneCamera3D? _scene3DInputCamera;

    internal int NativeScene3DCount => _scene3DHandles.Count;
    internal bool SupportsNativeScene3D => NativeAbiMinor() >= 16;
    internal bool SupportsPhysics3DMotion => NativeAbiMinor() >= 18;
    internal bool SupportsPhysics3DCylinder => NativeAbiMinor() >= 22;
    internal bool SupportsPhysics3DCapsule => NativeAbiMinor() >= 23;
    internal bool SupportsPhysics3DRotationLocks => NativeAbiMinor() >= 24;
    internal bool SupportsPhysics3DCollisionFilters => NativeAbiMinor() >= 27;
    internal bool SupportsPhysics3DSensors => NativeAbiMinor() >= 28;
    internal bool HasScene3DMovement => _world3D != 0 && _scene3DSnapshot.Any(p=>p.Enabled && (p.ControlSpeed>0||p.Character.HasValue));
    internal bool HasScene3DCharacter=>_world3D!=0&&_scene3DSnapshot.Any(p=>p.Enabled&&p.Character.HasValue);
    internal bool CanJump3D=>_world3D!=0&&_scene3DSnapshot.Any(p=>p.Enabled&&p.Character is {JumpSpeed:>0});
    private bool _jump3DQueued;
    private readonly Dictionary<Guid,CharacterJumpGrace3D> _characterJumpGrace=new();

    /// <summary>Inspect the selected live controller without consuming input or querying the physical solver.</summary>
    internal bool TryReadScene3DCharacterJump(Scene3DObjectId id,out CharacterJumpGrace3DStatus status)
    {
        status=default;
        if(_world3D==0||!_scene3DHandles.ContainsKey(id.Value))return false;
        foreach(var item in _scene3DSnapshot)
        {
            if(item.Id!=id.Value||!item.Enabled||item.Character is not { } settings)continue;
            _characterJumpGrace.TryGetValue(item.Id,out var grace);
            status=new(settings.JumpBufferMs,settings.CoyoteMs,grace.BufferTicks,grace.CoyoteTicks,
                _hasFocus&&_jump3DQueued&&settings.JumpSpeed>0);
            return true;
        }
        return false;
    }

    /// <summary>Stage native poses independently of the 2D World, then replace the previous scene atomically.</summary>
    internal void ConfigureScene3D(ScenePrimitive3D[] items, string keys=SceneMovementKeys.Default, SceneCamera3D? inputCamera=null)
    {
        ThrowIfDisposed();
        var snapshot = items.ToArray();
        if (!SceneMovementKeys.TryNormalize(keys,out var validKeys)) throw new ArgumentException("Invalid movement keys.",nameof(keys));
        ScenePrimitives3D.Validate(snapshot);
        if(inputCamera is { } camera&&!camera.IsValid)throw new InvalidDataException("Invalid 3D input camera.");
        bool needsPhysics=snapshot.Any(p=>p.Enabled && p.Body.HasValue);
        var enabledIds=snapshot.Where(p=>p.Enabled).Select(p=>p.Id).ToHashSet();
        var joints=snapshot.Where(p=>p.Enabled&&p.Joint is { } joint&&enabledIds.Contains(joint.Target)).ToArray();
        if(joints.Length!=0&&!SupportsPhysics3DDistanceJoints)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsJointUnavailable"));
        if(needsPhysics && NativeAbiMinor()<17)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsUnavailable"));
        if(snapshot.Any(p=>p.Enabled && p.Body is {HasMotionExtension:true}) && !SupportsPhysics3DMotion)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsMotionUnavailable"));
        if(snapshot.Any(p=>p.Enabled && p.Body is {Shape:"cylinder"}) && !SupportsPhysics3DCylinder)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsCylinderUnavailable"));
        if(snapshot.Any(p=>p.Enabled && p.Body is {Shape:"capsule"}) && !SupportsPhysics3DCapsule)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsCapsuleUnavailable"));
        if(snapshot.Any(p=>p.Enabled && p.Body is {RotationLocks:>0}) && !SupportsPhysics3DRotationLocks)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsRotationLocksUnavailable"));
        if(snapshot.Any(p=>p.Enabled&&p.Body is {Sensor:true})&&!SupportsPhysics3DSensors)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsSensorUnavailable"));
        if(snapshot.Any(p=>p.Enabled&&p.Body is {HasCollisionFilter:true})&&!SupportsPhysics3DCollisionFilters)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsCollisionFilterUnavailable"));
        if(snapshot.Any(p=>p.Enabled&&p.Character.HasValue)&&NativeAbiMinor()<25)
            throw new NotSupportedException(EditorLocalization.Get("Scene3DCharacterUnavailable"));
        // Older engines retain the existing static 3D rendering path and never load 1.16 symbols.
        if (!SupportsNativeScene3D || !snapshot.Any(p => p.Enabled))
        {
            ReleaseWorld3D();
            _scene3DSnapshot = snapshot;
            _scene3DInputCamera = inputCamera;
            return;
        }

        ulong staged = 0;
        var handles = new Dictionary<Guid, ulong>();
        var authoredJoints=new Dictionary<Guid,(ulong Handle,DistanceJoint3DDescription Description)>();
        try
        {
            var config = new ForgeWorldConfig
            {
                StructSize = (uint)Marshal.SizeOf<ForgeWorldConfig>(), WorldKind = 2,
                FixedDeltaSeconds = 1.0/60, MaxSubsteps = 5, TimeScale = 1
            };
            ThrowIfFailed(ForgeNative.CreateWorld(_engine, ref config, out staged), "Forge_CreateWorld(3D)");
            if(needsPhysics)
            {
                var gravity=new ForgeAbiPhysics3DConfig {StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DConfig>(),Y=-9.81f};
                var result=ForgeNative.EnablePhysics3D(_engine,staged,ref gravity);
                if(result==16)throw new NotSupportedException(EditorLocalization.Get("Scene3DPhysicsUnavailable"));
                ThrowIfFailed(result,"Forge_EnablePhysics3D");
            }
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
                    if(item.Body is { } body)
                    {
                        var desc=ForgeAbiPhysics3DBodyDesc.From(body);
                        if(body.Sensor)
                        {
                            var filter=ForgeAbiPhysics3DFilterDesc.From(body);
                            ThrowIfFailed(ForgeNative.AttachPhysicsSensor3D(_engine,staged,handle,ref desc,ref filter),
                                $"Forge_AttachPhysicsSensor3D({item.Id})");
                        }
                        else if(body.HasCollisionFilter)
                        {
                            var motion=ForgeAbiPhysics3DMotionDesc.From(body);
                            var filter=ForgeAbiPhysics3DFilterDesc.From(body);
                            ThrowIfFailed(ForgeNative.AttachPhysicsBody3DFiltered(_engine,staged,handle,ref desc,ref motion,body.RotationLocks,ref filter),
                                $"Forge_AttachPhysicsBody3DFiltered({item.Id})");
                        }
                        else if(body.RotationLocks!=0)
                        {
                            var motion=ForgeAbiPhysics3DMotionDesc.From(body);
                            ThrowIfFailed(ForgeNative.AttachPhysicsBody3DConstrained(_engine,staged,handle,ref desc,ref motion,body.RotationLocks),
                                $"Forge_AttachPhysicsBody3DConstrained({item.Id})");
                        }
                        else if(body.HasMotionExtension)
                        {
                            var motion=ForgeAbiPhysics3DMotionDesc.From(body);
                            ThrowIfFailed(ForgeNative.AttachPhysicsBody3DWithMotion(_engine,staged,handle,ref desc,ref motion),
                                $"Forge_AttachPhysicsBody3DWithMotion({item.Id})");
                        }
                        else ThrowIfFailed(ForgeNative.AttachPhysicsBody3D(_engine,staged,handle,ref desc),
                            $"Forge_AttachPhysicsBody3D({item.Id})");
                    }
                    handles.Add(item.Id, handle);
                }
                finally { Marshal.FreeHGlobal(pointer); }
            }
            // All bodies must exist before a scene-local link is resolved. Failure destroys only this staged world.
            foreach(var owner in joints)
            {
                var description=owner.Joint!.Value.Describe(owner.Id);
                var native=ForgeAbiPhysics3DDistanceJointDesc.From(description,handles[owner.Id],handles[description.Second.Value]);
                ThrowIfFailed(ForgeNative.CreatePhysicsDistanceJoint3D(_engine,staged,ref native,out var handle),
                    $"Forge_CreatePhysicsDistanceJoint3D({owner.Id})");
                if(handle==0)throw new InvalidDataException("Invalid staged 3D joint handle.");
                authoredJoints.Add(owner.Id,(handle,description));
            }
            if (_behaviourPaused)
                ThrowIfFailed(ForgeNative.SetWorldPaused(_engine, staged, 1), "Forge_SetWorldPaused(3D)");
            ReleaseWorld3D();
            _world3D = staged;
            _scene3DHandles = handles;
            _authoredDistanceJoints3D=authoredJoints;
            _scene3DSnapshot = snapshot;
            _scene3DInputCamera = inputCamera;
            if (_controlledEntity == 0) MovementKeys = validKeys;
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

    /// <summary>Resolve an enabled attached body by the separate scene-local 3D UUID.</summary>
    private bool TryResolveScene3DBody(Scene3DObjectId objectId,out ulong handle,out SceneBody3D body)
    {
        handle=0;body=default;
        if(_world3D==0||NativeAbiMinor()<17||objectId.Value==Guid.Empty||
            !_scene3DHandles.TryGetValue(objectId.Value,out handle))return false;
        foreach(var item in _scene3DSnapshot)
            if(item.Id==objectId.Value&&item.Enabled&&item.Body is { } attached)
            {body=attached;return true;}
        return false;
    }

    /// <summary>Read and validate a complete immutable Jolt body sample without advancing simulation.</summary>
    internal bool TryReadScene3DBody(Scene3DObjectId objectId,out PhysicsBody3DState sample)
    {
        ThrowIfDisposed();sample=default;
        return TryResolveScene3DBody(objectId,out ulong handle,out var body)&&TryReadScene3DBody(objectId,handle,body,out sample);
    }

    /// <summary>Validate the ABI payload once; diagnostic enumeration already has the resolved item.</summary>
    private bool TryReadScene3DBody(Scene3DObjectId objectId,ulong handle,SceneBody3D body,out PhysicsBody3DState sample)
    {
        sample=default;
        var state=new ForgeAbiPhysics3DBodyState { StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DBodyState>() };
        if(ForgeNative.GetPhysicsBody3DState(_engine,_world3D,handle,ref state)!=0 ||
            state.StructSize!=Marshal.SizeOf<ForgeAbiPhysics3DBodyState>() ||
            state.Motion!=(body.Motion=="dynamic"?3u:1u))return false;
        var result=new PhysicsBody3DState(objectId,(PhysicsBody3DMotion)state.Motion,new(state.X,state.Y,state.Z),
            new(state.QX,state.QY,state.QZ,state.QW),new(state.VX,state.VY,state.VZ),new(state.WX,state.WY,state.WZ));
        if(!result.IsValid)return false;
        sample=result;return true;
    }

    /// <summary>Apply validated native commands without modifying authoring data or the cached geometry.</summary>
    internal bool TryWriteScene3DBody(Scene3DObjectId objectId,ScenePhysics3DCommandKind kind,Vector3 value)
    {
        ThrowIfDisposed();
        float limit=kind switch
        {ScenePhysics3DCommandKind.Velocity=>100,ScenePhysics3DCommandKind.AngularVelocity=>25,
         ScenePhysics3DCommandKind.Impulse or ScenePhysics3DCommandKind.AngularImpulse=>10000,_=>-1};
        if(!(Math.Abs(value.X)<=limit&&Math.Abs(value.Y)<=limit&&Math.Abs(value.Z)<=limit)||
            !TryResolveScene3DBody(objectId,out ulong handle,out var body)||body.Motion!="dynamic"||
            (kind is ScenePhysics3DCommandKind.AngularVelocity or ScenePhysics3DCommandKind.AngularImpulse)&&NativeAbiMinor()<18)return false;
        return (kind switch{
            ScenePhysics3DCommandKind.Velocity=>ForgeNative.SetPhysicsBody3DVelocity(_engine,_world3D,handle,value.X,value.Y,value.Z),
            ScenePhysics3DCommandKind.Impulse=>ForgeNative.ApplyPhysicsBody3DImpulse(_engine,_world3D,handle,value.X,value.Y,value.Z),
            ScenePhysics3DCommandKind.AngularVelocity=>ForgeNative.SetPhysicsBody3DAngularVelocity(_engine,_world3D,handle,value.X,value.Y,value.Z),
            ScenePhysics3DCommandKind.AngularImpulse=>ForgeNative.ApplyPhysicsBody3DAngularImpulse(_engine,_world3D,handle,value.X,value.Y,value.Z),
            _=>1u})==0;
    }

    /// <summary>Read live Jolt state for enabled bodies using the same validation as the public SDK.</summary>
    internal SceneBody3DDiagnostic[] CapturePhysics3D()
    {
        ThrowIfDisposed();
        if(_world3D==0)return [];
        var result=new List<SceneBody3DDiagnostic>();
        foreach(var item in _scene3DSnapshot)
            if(item.Enabled&&item.Body is { } body&&_scene3DHandles.TryGetValue(item.Id,out ulong handle)&&
                TryReadScene3DBody(new(item.Id),handle,body,out var sample))
                result.Add(new(item.Id,item.Name,sample.Motion==PhysicsBody3DMotion.Dynamic,sample.Position,sample.Velocity,sample.AngularVelocity));
        return result.ToArray();
    }

    /// <summary>Read the nearest actual 3D collider contact without advancing or writing the current world.</summary>
    internal bool TryQueryScene3DSegment(Vector3 start,Vector3 end,uint mask,Guid? ignore,out Scene3DSegmentHit hit)
    {
        ThrowIfDisposed();
        hit=default;
        if(_world3D==0 || NativeAbiMinor()<19 || !FiniteDiagnostic(start) || !FiniteDiagnostic(end) ||
            mask is 0 or >3 || Vector3.DistanceSquared(start,end)<1e-8f)return false;
        ulong ignored=0;
        if(ignore is Guid id && (!_scene3DHandles.TryGetValue(id,out ignored) ||
           !_scene3DSnapshot.Any(p=>p.Id==id && p.Enabled && p.Body.HasValue)))return false;
        var query=new ForgeAbiPhysics3DSegmentQuery
        {
            StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DSegmentQuery>(),Mask=mask,IgnoreEntity=ignored,
            StartX=start.X,StartY=start.Y,StartZ=start.Z,EndX=end.X,EndY=end.Y,EndZ=end.Z
        };
        var result=new ForgeAbiPhysics3DSegmentHit {StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DSegmentHit>()};
        if(ForgeNative.QueryPhysics3DSegment(_engine,_world3D,ref query,ref result)!=0 ||
            result.StructSize!=Marshal.SizeOf<ForgeAbiPhysics3DSegmentHit>() || result.Hit>1 || result.Reserved!=0 ||
            result.Fraction is <0 or >1 || !float.IsFinite(result.Fraction))return false;
        var point=new Vector3(result.PointX,result.PointY,result.PointZ);
        var normal=new Vector3(result.NormalX,result.NormalY,result.NormalZ);
        if(!FiniteDiagnostic(point)||!FiniteDiagnostic(normal))return false;
        Guid? entity=null;
        if(result.Hit!=0)
        {
            Guid bound=_scene3DHandles.FirstOrDefault(pair=>pair.Value==result.Entity).Key;
            if(bound==Guid.Empty || !_scene3DSnapshot.Any(p=>p.Id==bound && p.Enabled && p.Body is {Sensor:false}))return false;
            entity=bound;
        }
        else if(result.Entity!=0 || result.Fraction!=1 || normal!=Vector3.Zero)return false;
        hit=new(entity,result.Fraction,point,normal);
        return true;
    }

    /// <summary>Read one actual collider sweep from ABI 1.25, resolving only live scene-local counterparts.</summary>
    internal bool TryQueryScene3DGround(in GroundProbe3DQuery query,out GroundProbe3DHit hit)
    {
        ThrowIfDisposed();hit=default;
        if(_world3D==0||NativeAbiMinor()<25||!query.IsValid||
            !TryResolveScene3DBody(query.Source,out ulong source,out var sourceBody)||sourceBody.Sensor)return false;
        var native=new ForgeAbiPhysics3DGroundQuery
        {
            StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DGroundQuery>(),Mask=(uint)query.Mask,
            SourceEntity=source,Distance=query.Distance,MinNormalY=query.MinNormalY
        };
        var result=new ForgeAbiPhysics3DGroundHit{StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DGroundHit>()};
        if(ForgeNative.QueryPhysics3DGround(_engine,_world3D,ref native,ref result)!=0||
            result.StructSize!=Marshal.SizeOf<ForgeAbiPhysics3DGroundHit>()||result.Hit>1||result.Reserved!=0)return false;
        var point=new Vector3(result.PointX,result.PointY,result.PointZ);
        var normal=new Vector3(result.NormalX,result.NormalY,result.NormalZ);
        if(result.Hit==0)return result.Entity==0&&result.Fraction==1&&point==Vector3.Zero&&normal==Vector3.Zero;
        if(result.Entity==source||result.Entity==0)return false;
        var bound=new Scene3DObjectId(_scene3DHandles.FirstOrDefault(pair=>pair.Value==result.Entity).Key);
        if(!TryResolveScene3DBody(bound,out ulong live,out var body)||live!=result.Entity||body.Sensor||
            (native.Mask&(body.Motion=="dynamic"?2u:1u))==0)return false;
        var sample=new GroundProbe3DHit(true,bound,result.Fraction,point,normal);
        if(!sample.IsValidFor(in query))return false;
        hit=sample;return true;
    }

    /// <summary>Capture one complete ABI 1.20 sphere query; resolve and validate every live 3D handle.</summary>
    internal unsafe bool TryQueryScene3DSphere(in SphereOverlap3DQuery query,out Scene3DObjectId[] objects)
    {
        ThrowIfDisposed();objects=[];
        if(_world3D==0||NativeAbiMinor()<20||!query.IsValid)return false;
        ulong ignored=0;
        if(query.Ignore is { } id&&!TryResolveScene3DBody(id,out ignored,out _))return false;
        var native=new ForgeAbiPhysics3DSphereQuery
        {
            StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DSphereQuery>(),Mask=(uint)query.Mask,IgnoreEntity=ignored,
            CenterX=query.Center.X,CenterY=query.Center.Y,CenterZ=query.Center.Z,Radius=query.Radius
        };
        const int Capacity=256;
        ulong* handles=stackalloc ulong[Capacity];
        if(ForgeNative.OverlapPhysicsSphere3D(_engine,_world3D,ref native,(IntPtr)handles,Capacity,out uint count)!=0||
            count>Capacity)return false;
        var result=new Scene3DObjectId[count];
        for(int i=0;i<result.Length;i++)
        {
            ulong handle=handles[i];
            if(handle==0||handle==ignored||(i>0&&handles[i-1]>=handle))return false;
            var bound=new Scene3DObjectId(_scene3DHandles.FirstOrDefault(pair=>pair.Value==handle).Key);
            if(!TryResolveScene3DBody(bound,out ulong live,out var body)||live!=handle||body.Sensor||
                (native.Mask&(body.Motion=="dynamic"?2u:1u))==0)return false;
            result[i]=bound;
        }
        objects=result;return true;
    }

    /// <summary>Read ABI 1.21 contact handles and resolve the complete sorted unique 3D scene sample.</summary>
    internal unsafe bool TryQueryScene3DLastStepContacts(Scene3DObjectId objectId,out Scene3DObjectId[] objects)
    {
        ThrowIfDisposed();objects=[];
        if(_world3D==0||NativeAbiMinor()<21||!TryResolveScene3DBody(objectId,out ulong source,out _))return false;
        const int Capacity=256;
        ulong* handles=stackalloc ulong[Capacity];
        if(ForgeNative.GetPhysicsBody3DLastStepContacts(_engine,_world3D,source,(IntPtr)handles,Capacity,out uint count)!=0||
            count>=Capacity)return false;
        var result=new Scene3DObjectId[count];
        for(int i=0;i<result.Length;i++)
        {
            ulong handle=handles[i];
            if(handle==0||handle==source||(i>0&&handles[i-1]>=handle))return false;
            var bound=new Scene3DObjectId(_scene3DHandles.FirstOrDefault(pair=>pair.Value==handle).Key);
            if(!TryResolveScene3DBody(bound,out ulong live,out var other)||live!=handle||other.Sensor)return false;
            result[i]=bound;
        }
        objects=result;return true;
    }

    /// <summary>Read ABI 1.26 persistent contact handles and resolve the complete sorted unique 3D scene sample.</summary>
    internal bool TryQueryScene3DContacts(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects)=>
        TryQueryScene3DPairs(objectId,set,false,out objects);

    /// <summary>Read separate ABI 1.28 non-solid sensor pairs using the same snapshot validation.</summary>
    internal bool TryQueryScene3DSensorContacts(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects)=>
        TryQueryScene3DPairs(objectId,set,true,out objects);

    /// <summary>Resolve either complete ordered solver pair snapshot; reject unexpected pair kind.</summary>
    private unsafe bool TryQueryScene3DPairs(Scene3DObjectId objectId,Physics3DContactSet set,bool sensor,out Scene3DObjectId[] objects)
    {
        ThrowIfDisposed();objects=[];
        if(_world3D==0||NativeAbiMinor()<(sensor?28:26)||set is not (Physics3DContactSet.Active or Physics3DContactSet.Began or Physics3DContactSet.Ended)||!TryResolveScene3DBody(objectId,out ulong source,out var sourceBody))return false;
        const int Capacity=256;
        ulong* handles=stackalloc ulong[Capacity];
        uint count;
        var code=sensor?ForgeNative.GetPhysicsBody3DSensorContacts(_engine,_world3D,source,(uint)set,(IntPtr)handles,Capacity,out count):
            ForgeNative.GetPhysicsBody3DContacts(_engine,_world3D,source,(uint)set,(IntPtr)handles,Capacity,out count);
        if(code!=0||count>=Capacity)return false;
        var result=new Scene3DObjectId[count];
        for(int i=0;i<result.Length;i++)
        {
            ulong handle=handles[i];
            if(handle==0||handle==source||(i>0&&handles[i-1]>=handle))return false;
            var bound=new Scene3DObjectId(_scene3DHandles.FirstOrDefault(pair=>pair.Value==handle).Key);
            if(!TryResolveScene3DBody(bound,out ulong live,out var other)||live!=handle||(sourceBody.Sensor||other.Sensor)!=sensor)return false;
            result[i]=bound;
        }
        objects=result;return true;
    }

    private static bool FiniteDiagnostic(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);

    /// <summary>Change only a live enabled instance's native pose; the imported mesh, tint and authored data stay unchanged.</summary>
    internal bool TrySetScene3DPose(Guid id, Vector3 position, Vector3 rotation, Vector3 scale)
    {
        ThrowIfDisposed();
        if (!_scene3DHandles.TryGetValue(id, out ulong handle)) return false;
        var candidate = _scene3DSnapshot.Single(p => p.Id == id) with
        { Position = position, Rotation = rotation, Scale = scale };
        if (!candidate.IsValid || candidate.Body.HasValue) return false;
        var pose = ForgeAbiTransform3D.From(candidate);
        ThrowIfFailed(ForgeNative.SetEntityTransform3D(_engine, _world3D, handle, ref pose),
            $"Forge_SetEntityTransform3D({id})");
        return true;
    }

    /// <summary>Advance the separate World with the same bounded input delta as the 2D World.</summary>
    private void AdvanceWorld3D(double delta, uint expectedSteps)
    {
        if (_world3D == 0) return;
        if(expectedSteps>0)DriveScene3DCharacters();
        var result = new ForgeUpdateResult { StructSize = (uint)Marshal.SizeOf<ForgeUpdateResult>() };
        ThrowIfFailed(ForgeNative.UpdateWorld(_engine, _world3D, delta, ref result), "Forge_UpdateWorld(3D)");
        if (result.StepsExecuted != expectedSteps)
            throw new InvalidOperationException("2D and 3D World fixed steps are out of sync.");
        AdvanceScene3DMotion(result.StepsExecuted);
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
        DriveScene3DCharacters();
        ThrowIfFailed(ForgeNative.StepWorld(_engine, _world3D), "Forge_StepWorld(3D)");
        AdvanceScene3DMotion(1);
    }

    /// <summary>Drive only fixed ticks with real Jolt velocity and ground geometry; never teleport a physical body.</summary>
    private void DriveScene3DCharacters()
    {
        bool jump=_jump3DQueued&&_hasFocus;
        _jump3DQueued=false;
        if(!HasScene3DCharacter||GameEnded||PendingScene is not null)return;
        var direction=Scene3DInputDirection();
        foreach(var item in _scene3DSnapshot)
        {
            if(!item.Enabled||item.Character is not { } settings)continue;
            var id=new Scene3DObjectId(item.Id);
            if(!TryReadScene3DBody(id,out var body))throw new InvalidOperationException("3D character body unavailable.");
            float vertical=body.Velocity.Y;
            if(_hasFocus&&settings.JumpSpeed>0)
            {
                _characterJumpGrace.TryGetValue(item.Id,out var grace);
                bool eligible=vertical<=.1f;
                bool supported=false;
                // Legacy characters only probe for a press; buffered input and coyote time opt into additional queries.
                if(eligible&&(jump||grace.HasPending||settings.CoyoteMs>0))
                {
                    var query=new GroundProbe3DQuery(id,.12f,.65f);
                    if(!TryQueryScene3DGround(in query,out var ground))
                        throw new InvalidOperationException("3D character ground probe unavailable.");
                    supported=ground.HasHit;
                }
                if(grace.Advance(jump,supported,eligible,settings.JumpBufferMs,settings.CoyoteMs))
                    vertical=settings.JumpSpeed;
                if(settings.HasJumpGrace)_characterJumpGrace[item.Id]=grace;
            }
            var horizontal=new Vector3(body.Velocity.X,0,body.Velocity.Z);
            var move=settings.CameraRelative&&_scene3DInputCamera is { } camera?camera.HorizontalMovement(direction):direction;
            var target=move*settings.WalkSpeed;
            // Rate limiting uses measured solver velocity, preserves Y, and is bypassed on focus loss.
            float rate=direction==Vector3.Zero?settings.Braking:settings.Acceleration;
            if(_hasFocus&&rate>0)
            {
                var delta=target-horizontal;
                float length=delta.Length(),limit=rate/60f;
                if(length>limit)target=horizontal+delta*(limit/length);
            }
            var velocity=target+new Vector3(0,vertical,0);
            if(velocity!=body.Velocity&&!TryWriteScene3DBody(id,ScenePhysics3DCommandKind.Velocity,velocity))
                throw new InvalidOperationException("3D character velocity rejected.");
        }
    }

    /// <summary>Use the shared scene input mapping, normalizing diagonal movement.</summary>
    private Vector3 Scene3DInputDirection()
    {
        int HeldSlot(int slot)=>_hasFocus&&(_keys&(0x11<<slot))!=0?1:0;
        var direction=new Vector3(HeldSlot(3)-HeldSlot(1),0,HeldSlot(2)-HeldSlot(0));
        return direction.LengthSquared()>1?Vector3.Normalize(direction):direction;
    }

    /// <summary>Integrate authored Euler rates and focus-safe keyboard motion on fixed ticks in native poses.</summary>
    private void AdvanceScene3DMotion(uint steps)
    {
        if (steps == 0 || GameEnded || PendingScene is not null ||
            !_scene3DSnapshot.Any(p => p.Enabled && (p.AngularVelocity != Vector3.Zero || p.ControlSpeed>0))) return;
        // Slots 0–3 are scene-local physical letters; 4–7 are their permanent arrow alternatives.
        var direction=Scene3DInputDirection();
        float dt=steps/60f;
        foreach (var item in CaptureScene3D())
        {
            if (!item.Enabled || item.Body.HasValue) continue;
            var rotation=item.Rotation;var position=item.Position;
            if (item.AngularVelocity!=Vector3.Zero)
            {
                rotation += item.AngularVelocity * dt;
                // Signed remainder represents the same pose and stays within the native range.
                rotation = new(rotation.X % 360, rotation.Y % 360, rotation.Z % 360);
            }
            if (direction != Vector3.Zero && item.ControlSpeed>0)
                position=Vector3.Clamp(position+direction*item.ControlSpeed*dt,new(-100),new(100));
            if (position!=item.Position || rotation!=item.Rotation)
                _ = TrySetScene3DPose(item.Id, position, rotation, item.Scale);
        }
    }

    /// <summary>Release the runtime-owned 3D World and every native entity, independent of the 2D World.</summary>
    private void ReleaseWorld3D()
    {
        if (_world3D != 0 && _engine != 0) _ = ForgeNative.DestroyWorld(_engine, _world3D);
        _world3D = 0;
        _jump3DQueued=false;
        _characterJumpGrace.Clear();
        _sceneDistanceJoints3D.Clear();
        _authoredDistanceJoints3D.Clear();
        _scene3DHandles.Clear();
        _scene3DSnapshot = [];
        _scene3DInputCamera = null;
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

/// <summary>ABI 1.18 initial angular velocity and damping; remains separate from the ABI 1.17 description.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DMotionDesc
{
    internal uint StructSize;
    internal float WX,WY,WZ,LinearDamping,AngularDamping;
    internal static ForgeAbiPhysics3DMotionDesc From(SceneBody3D body)=>new()
    {
        StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DMotionDesc>(),
        WX=body.AngularVelocity.X,WY=body.AngularVelocity.Y,WZ=body.AngularVelocity.Z,
        LinearDamping=body.LinearDamping,AngularDamping=body.AngularDamping
    };
}

/// <summary>ABI 1.27, separate 16-byte immutable initial collision filter.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DFilterDesc
{
    internal uint StructSize,CollisionLayer,CollisionMask,Reserved;
    internal static ForgeAbiPhysics3DFilterDesc From(SceneBody3D body)=>new()
    {
        StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DFilterDesc>(),
        CollisionLayer=body.CollisionLayer,CollisionMask=body.CollisionMask
    };
}

internal static partial class ForgeNative
{
    [LibraryImport("forge_abi",EntryPoint="Forge_AttachPhysicsBody3DFiltered")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint AttachPhysicsBody3DFiltered(ulong engine,ulong world,ulong entity,ref ForgeAbiPhysics3DBodyDesc desc,
        ref ForgeAbiPhysics3DMotionDesc motion,uint rotationLocks,ref ForgeAbiPhysics3DFilterDesc filter);

    [LibraryImport("forge_abi",EntryPoint="Forge_AttachPhysicsSensor3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint AttachPhysicsSensor3D(ulong engine,ulong world,ulong entity,ref ForgeAbiPhysics3DBodyDesc desc,
        ref ForgeAbiPhysics3DFilterDesc filter);

    [LibraryImport("forge_abi",EntryPoint="Forge_AttachPhysicsBody3DWithMotion")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint AttachPhysicsBody3DWithMotion(ulong engine,ulong world,ulong entity,ref ForgeAbiPhysics3DBodyDesc desc,ref ForgeAbiPhysics3DMotionDesc motion);
    [LibraryImport("forge_abi",EntryPoint="Forge_AttachPhysicsBody3DConstrained")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint AttachPhysicsBody3DConstrained(ulong engine,ulong world,ulong entity,ref ForgeAbiPhysics3DBodyDesc desc,ref ForgeAbiPhysics3DMotionDesc motion,uint rotationLocks);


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

/// <summary>ABI 1.17 fixed-layout gravity configuration.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DConfig
{
    internal uint StructSize;
    internal float X,Y,Z;
}

/// <summary>ABI 1.17 fixed-layout explicitly sized body description.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DBodyDesc
{
    internal uint StructSize,Motion,Shape,Reserved;
    internal float HalfX,HalfY,HalfZ,Radius,VX,VY,VZ,Density,Friction,Restitution,GravityFactor;

    internal static ForgeAbiPhysics3DBodyDesc From(SceneBody3D b) => new()
    {
        StructSize=(uint)Marshal.SizeOf<ForgeAbiPhysics3DBodyDesc>(),
        Motion=b.Motion=="dynamic"?3u:1u,Shape=b.Shape switch {"sphere"=>2u,"cylinder"=>3u,"capsule"=>4u,_=>1u},
        HalfX=b.HalfExtent.X,HalfY=b.HalfExtent.Y,HalfZ=b.HalfExtent.Z,Radius=b.Radius,
        VX=b.Velocity.X,VY=b.Velocity.Y,VZ=b.Velocity.Z,Density=b.Density,
        Friction=b.Friction,Restitution=b.Restitution,GravityFactor=b.GravityFactor
    };
}

/// <summary>ABI 1.17 60-byte caller-owned readback, orientation XYZW and angular velocity radians/s.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DBodyState
{
    internal uint StructSize,Motion;
    internal float X,Y,Z,QX,QY,QZ,QW,VX,VY,VZ,WX,WY,WZ;
}

internal static partial class ForgeNative
{
    [LibraryImport("forge_abi",EntryPoint="Forge_GetPhysicsBody3DState")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint GetPhysicsBody3DState(ulong engine,ulong world,ulong entity,ref ForgeAbiPhysics3DBodyState state);

    [LibraryImport("forge_abi",EntryPoint="Forge_SetPhysicsBody3DVelocity")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint SetPhysicsBody3DVelocity(ulong engine,ulong world,ulong entity,float x,float y,float z);
    [LibraryImport("forge_abi",EntryPoint="Forge_ApplyPhysicsBody3DImpulse")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint ApplyPhysicsBody3DImpulse(ulong engine,ulong world,ulong entity,float x,float y,float z);
    [LibraryImport("forge_abi",EntryPoint="Forge_SetPhysicsBody3DAngularVelocity")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint SetPhysicsBody3DAngularVelocity(ulong engine,ulong world,ulong entity,float x,float y,float z);
    [LibraryImport("forge_abi",EntryPoint="Forge_ApplyPhysicsBody3DAngularImpulse")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint ApplyPhysicsBody3DAngularImpulse(ulong engine,ulong world,ulong entity,float x,float y,float z);

    [LibraryImport("forge_abi",EntryPoint="Forge_EnablePhysics3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint EnablePhysics3D(ulong engine,ulong world,ref ForgeAbiPhysics3DConfig config);

    [LibraryImport("forge_abi",EntryPoint="Forge_AttachPhysicsBody3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint AttachPhysicsBody3D(ulong engine,ulong world,ulong entity,ref ForgeAbiPhysics3DBodyDesc desc);
}


/// <summary>Read-only segment result in world metres and a scene-local UUID, never a renderer object handle.</summary>
internal readonly record struct Scene3DSegmentHit(Guid? Entity,float Fraction,Vector3 Point,Vector3 Normal);

[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DSegmentQuery
{
    internal uint StructSize,Mask;
    internal ulong IgnoreEntity;
    internal float StartX,StartY,StartZ,EndX,EndY,EndZ;
}
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DSegmentHit
{
    internal uint StructSize,Hit;
    internal ulong Entity;
    internal float Fraction,PointX,PointY,PointZ,NormalX,NormalY,NormalZ;
    internal uint Reserved;
}
internal static partial class ForgeNative
{
    [LibraryImport("forge_abi",EntryPoint="Forge_QueryPhysics3DSegment")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint QueryPhysics3DSegment(ulong engine,ulong world,ref ForgeAbiPhysics3DSegmentQuery query,ref ForgeAbiPhysics3DSegmentHit hit);
}

/// <summary>ABI 1.20 sphere query, 32 bytes including an optional native handle.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DSphereQuery
{
    internal uint StructSize,Mask;
    internal ulong IgnoreEntity;
    internal float CenterX,CenterY,CenterZ,Radius;
}
internal static partial class ForgeNative
{
    /// <summary>Read a complete bounded caller-owned snapshot of live overlapping handles.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_OverlapPhysicsSphere3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint OverlapPhysicsSphere3D(ulong engine,ulong world,ref ForgeAbiPhysics3DSphereQuery query,
        IntPtr buffer,uint capacity,out uint requiredCount);
}

internal static partial class ForgeNative
{
    /// <summary>Read the complete caller-owned last-step contact snapshot of an attached 3D body.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_GetPhysicsBody3DLastStepContacts")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint GetPhysicsBody3DLastStepContacts(ulong engine,ulong world,ulong entity,
        IntPtr buffer,uint capacity,out uint requiredCount);

    /// <summary>Read persistent solver partners or the latest transition set without consuming it.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_GetPhysicsBody3DContacts")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint GetPhysicsBody3DContacts(ulong engine,ulong world,ulong entity,uint set,
        IntPtr buffer,uint capacity,out uint requiredCount);

    /// <summary>Read sensor partners, distinct from solver solid contacts.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_GetPhysicsBody3DSensorContacts")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint GetPhysicsBody3DSensorContacts(ulong engine,ulong world,ulong entity,uint set,
        IntPtr buffer,uint capacity,out uint requiredCount);
}

/// <summary>ABI 1.25 bounded downward cast of a live attached body (24 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DGroundQuery
{
    internal uint StructSize,Mask;
    internal ulong SourceEntity;
    internal float Distance,MinNormalY;
}

/// <summary>ABI 1.25 support result (48 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiPhysics3DGroundHit
{
    internal uint StructSize,Hit;
    internal ulong Entity;
    internal float Fraction,PointX,PointY,PointZ,NormalX,NormalY,NormalZ;
    internal uint Reserved;
}
internal static partial class ForgeNative
{
    /// <summary>Read actual supporting collider geometry without stepping the world.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_QueryPhysics3DGround")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint QueryPhysics3DGround(ulong engine,ulong world,ref ForgeAbiPhysics3DGroundQuery query,ref ForgeAbiPhysics3DGroundHit hit);
}
