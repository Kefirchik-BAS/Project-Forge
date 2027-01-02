using Avalonia;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ProjectForge.Editor;

/// <summary>
/// Owns one native EngineHost session and the ECS World used by the editor runtime preview.
/// </summary>
internal sealed partial class EngineRuntimeService : IDisposable
{
    private ulong _engine;
    private ulong _world;
    private bool _disposed;
    private bool _rendererActive;
    private string? _rendererBackendName;

    /// <summary>Indicates whether the optional native GPU renderer is currently attached.</summary>
    public bool RendererActive => _rendererActive;

    /// <summary>Returns the active backend name for the runtime preview header.</summary>
    public string? RendererBackendName => _rendererBackendName;
    // Preserve painter order across both preview backends.
    private readonly List<(Guid Key, ulong Value, string Name)> _entityHandles = new();
    // UUID lookup is independent of the authored painter-order list and scoped to this world.
    private readonly RuntimeEntityIndex _entityIndex = new();
    // Bounded by this World's fixed entity catalog; immutable entries never escape as writable state.
#if FORGE_EDITOR_TEST
    internal static bool PreviousAnimationStartupRegionReadForSmoke { get; set; }
    internal static bool PreviousStartupColliderReadForSmoke { get; set; }
    internal static bool PreviousStartupAnimationPreflightForSmoke { get; set; }
#endif
    private readonly Dictionary<ulong, RuntimeEntitySnapshot> _snapshotCache = new();
    private RuntimeSnapshotFrame? _snapshotFrame;
    private readonly Dictionary<ulong, (byte[] Bytes, string? Path)> _spritePathCache = new();
    private static readonly uint Transform2DSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>();
    public int ActiveObjectCount => _entityHandles.Count + NativeScene3DCount;
    internal SceneTileMap TileMap { get; private set; } = SceneTileMap.Empty;
    internal bool DepthSortEnabled { get; private set; }

    private readonly PreviewPainterOrder<RuntimeEntitySnapshot> _painterOrder = new(
        static value => value.Presentation?.RenderLayer ?? 0,
        static value => (value.Presentation ?? SceneSpritePresentation.Default).Depth(value.Transform));

    /// <summary>Shared stable back-to-front order, including changed immutable frames with unchanged ordering.</summary>
    internal IEnumerable<RuntimeEntitySnapshot> DrawOrder(IReadOnlyList<RuntimeEntitySnapshot> snapshots) =>
        _painterOrder.Order(snapshots, DepthSortEnabled, snapshots is RuntimeSnapshotFrame);

    // Scene presentation state, initialized from the authored settings; graph changes are session-local.
    private readonly Dictionary<Guid, SceneSpritePresentation> _presentations = new();
    private readonly HashSet<Guid> _materialEntities = new();
    private readonly Dictionary<Guid, TileSourceRect> _spriteRegions=new();

    /// <summary>
    /// Installs the native library resolver before the first ABI call.
    /// </summary>
    static EngineRuntimeService()
    {
        NativeLibrary.SetDllImportResolver(typeof(ForgeNative).Assembly, ResolveNativeLibrary);
    }

    /// <summary>
    /// Starts the native EngineHost, creates a 2D World and mirrors the supplied scene entity UUIDs.
    /// </summary>
    public EngineRuntimeService(string projectDirectory, IEnumerable<ForgeSceneEntity> sceneEntities)
    {
        try
        {
            var root = Path.GetFullPath(projectDirectory);
            if (!Directory.Exists(root))
            {
                throw new DirectoryNotFoundException($"Project directory does not exist: {root}");
            }

            var rootBytes = Encoding.UTF8.GetBytes(root);
            var rootPointer = Marshal.AllocHGlobal(rootBytes.Length);
            try
            {
                Marshal.Copy(rootBytes, 0, rootPointer, rootBytes.Length);
                var hostConfig = new ForgeHostConfig
                {
                    StructSize = (uint)Marshal.SizeOf<ForgeHostConfig>(),
                    Flags = 0,
                    ProjectRootUtf8 = rootPointer,
                    ProjectRootLength = (uint)rootBytes.Length,
                    DiagnosticsPathUtf8 = IntPtr.Zero,
                    DiagnosticsPathLength = 0
                };

                var initializeResult = ForgeNative.Initialize(ref hostConfig, out _engine);
                if (initializeResult == 7) // FORGE_PERMISSION_DENIED
                {
                    var detail = ReadLastError();
                    throw new UnauthorizedAccessException(
                        EditorLocalization.Format("PreviewAccessDenied", root, detail));
                }
                ThrowIfFailed(initializeResult, "Forge_Initialize");
            }
            finally
            {
                Marshal.FreeHGlobal(rootPointer);
            }

            var worldConfig = new ForgeWorldConfig
            {
                StructSize = (uint)Marshal.SizeOf<ForgeWorldConfig>(),
                WorldKind = 1,
                FixedDeltaSeconds = 1.0 / 60.0,
                MaxSubsteps = 5,
                TimeScale = 1.0,
                Flags = 0
            };
            ThrowIfFailed(ForgeNative.CreateWorld(_engine, ref worldConfig, out _world), "Forge_CreateWorld");

            var allEntities = sceneEntities.ToArray();
            SceneDistanceJoint2D.ValidateScene(allEntities);
            SceneParticleEmitter.ValidateScene(allEntities);
            SceneTriggerZone2D.ValidateScene(allEntities);
            var startupAnimations=UseStartupAnimationProjection(allEntities)?
                new Dictionary<ForgeSceneEntity,SceneAnimationLibrary>(ReferenceEqualityComparer.Instance):null;
            SceneSpriteRegion.ValidateAssets(root,allEntities,startupAnimations);
            var enabledEntities = allEntities.Where(e => e.Enabled).ToArray();
            SceneBox2D?[]? startupBodies=null;
            bool requiresPhysics;
            if(UseStartupColliderProjection(enabledEntities))
            {
                startupBodies=new SceneBox2D?[enabledEntities.Length];
                requiresPhysics=false;
                // Keep the original strict graph-target read and decor diagnostic order; defer physics and Parts to the old stages.
                for(int i=0;i<enabledEntities.Length;i++)
                {
                    var entity=enabledEntities[i];
                    var body=SceneBox2D.Read(entity);
                    startupBodies[i]=body;
                    if(ProjectService.IsGraphTransformTarget(entity,body))_graphTransformTargets.Add(entity.Id);
                    requiresPhysics|=body is {Dynamic:true} or {Moving:true} or {OneWay:true};
                }
            }
            else
            {
                _graphTransformTargets.UnionWith(enabledEntities.Where(ProjectService.IsGraphTransformTarget).Select(entity => entity.Id));
                requiresPhysics=enabledEntities.Any(e=>SceneBox2D.Read(e) is {Dynamic:true} or {Moving:true} or {OneWay:true});
            }
            if(requiresPhysics)EnablePhysics();
            for(int i=0;i<enabledEntities.Length;i++)
            {
                var sceneEntity=enabledEntities[i];
                if((startupBodies is null?SceneBox2D.Read(sceneEntity):startupBodies[i]) is { } box)
                    _boxes[sceneEntity.Id] = (box, box.Parts(ForgeSceneTransform2D.Read(sceneEntity)));
                if(SceneTriggerZone2D.Read(sceneEntity) is {} zone)
                {
                    _separateTriggerZones.Add(sceneEntity.Id,zone);
                    if(sceneEntity.Components.All(c=>c.TypeId is "forge.transform2d" or SceneTriggerZone2D.TypeId or SceneParticleEmitter.TypeId or SceneLighting2D.TypeId or SceneShadow2D.TypeId))
                        _triggerZoneOnlyEntities.Add(sceneEntity.Id);
                }
                var uuidBytes = Convert.FromHexString(sceneEntity.Id.ToString("N"));
                var uuidPointer = Marshal.AllocHGlobal(16);
                ulong entityHandle;
                try
                {
                    Marshal.Copy(uuidBytes, 0, uuidPointer, 16);
                    ThrowIfFailed(
                        ForgeNative.CreateEntity(_engine, _world, uuidPointer, out entityHandle),
                        $"Forge_CreateEntity({sceneEntity.Id})");
                }
                finally
                {
                    Marshal.FreeHGlobal(uuidPointer);
                }

                _entityHandles.Add((sceneEntity.Id, entityHandle, sceneEntity.Name));
                _entityIndex.Add(sceneEntity.Id, entityHandle);

                var sceneTransform = ForgeSceneTransform2D.Read(sceneEntity);
                var nativeTransform = new ForgeAbiTransform2D
                {
                    StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>(),
                    PositionX = sceneTransform.PositionX,
                    PositionY = sceneTransform.PositionY,
                    RotationDegrees = sceneTransform.RotationDegrees,
                    ScaleX = sceneTransform.ScaleX,
                    ScaleY = sceneTransform.ScaleY
                };
                ThrowIfFailed(
                    ForgeNative.SetEntityTransform2D(_engine, _world, entityHandle, ref nativeTransform),
                    $"Forge_SetEntityTransform2D({sceneEntity.Id})");

                if (_physicsEnabled && _boxes.TryGetValue(sceneEntity.Id, out var collider))
                    AttachPhysics(sceneEntity, entityHandle, collider.Shape, sceneTransform);
                var library=startupAnimations is null?SceneAnimationLibrary.Read(sceneEntity):startupAnimations.GetValueOrDefault(sceneEntity);
                bool animated=InitializeSprite(sceneEntity,entityHandle,library);
                InitializeParticles(sceneEntity, entityHandle);
                InitializeLight(sceneEntity);
#if FORGE_EDITOR_TEST
                if(PreviousAnimationStartupRegionReadForSmoke)animated=SceneSpriteAnimation.Read(sceneEntity) is not null;
#endif
                if(!animated&&SceneSpriteRegion.Read(sceneEntity) is {} region) _spriteRegions.Add(sceneEntity.Id,region);
                if (SceneSpritePresentation.Read(sceneEntity) is { } presentation) _presentations.Add(sceneEntity.Id, presentation);
                if (SceneMaterials.Read(sceneEntity).HasValue) _materialEntities.Add(sceneEntity.Id);
            }
            AttachDistanceJoints(allEntities);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Only retain preflight libraries for a dense animated scene; small and sparse startup retains the old path.</summary>
    private static bool UseStartupAnimationProjection(ForgeSceneEntity[] entities)
    {
#if FORGE_EDITOR_TEST
        if(PreviousStartupAnimationPreflightForSmoke)return false;
#endif
        if(entities.Length<128)return false;
        int animated=0;
        foreach(var entity in entities)
            if(entity.Enabled&&entity.Components is not null&&entity.Components.Any(c=>c?.TypeId==SceneSpriteAnimation.TypeId)&&++animated>=64)
                return true;
        return false;
    }

    /// <summary>Only project a dense set of expensive JSON mask reads; small and typed scenes retain the original startup path.
    /// This is a conservative eligibility check only; malformed components still go through their original strict reader.</summary>
    private static bool UseStartupColliderProjection(ForgeSceneEntity[] entities)
    {
#if FORGE_EDITOR_TEST
        if(PreviousStartupColliderReadForSmoke)return false;
#endif
        if(entities.Length<128)return false;
        int encodedMasks=0;
        foreach(var entity in entities)
        {
            if(entity.Components is null)continue;
            foreach(var component in entity.Components)
            {
                if(component?.TypeId!=SceneBox2D.TypeId)continue;
                if(component.Data is not null&&component.Data.TryGetValue("mask",out var mask)&&
                    mask is System.Text.Json.JsonElement {ValueKind:System.Text.Json.JsonValueKind.String}&&++encodedMasks>=64)
                    return true;
                break;
            }
        }
        return false;
    }

    /// <summary>
    /// Advances the native World by one measured frame delta and returns fixed-step statistics.
    /// </summary>
    public ForgeUpdateResult Update(double frameDeltaSeconds)
    {
        BeginLogicBreakpointAdvance();
        bool dispatch = !_behaviourPaused && !GameEnded && PendingScene is null;
        var result = UpdateCore(frameDeltaSeconds);
        if (dispatch && _behaviourRuntime is not null && double.IsFinite(frameDeltaSeconds))
            _behaviourRuntime.Update((float)Math.Clamp(LogicBreakpointHitThisAdvance ? Math.Min(frameDeltaSeconds, result.StepsExecuted / 60.0) : frameDeltaSeconds, 0, 5.0 / 60));
        return result;
    }

    /// <summary>Advances the native simulation, preserving its original slicing and catch-up contract.</summary>
    private ForgeUpdateResult UpdateCore(double frameDeltaSeconds)
    {
        ThrowIfDisposed();
        // Split platform and timer worlds to preserve event ordering within the native five-step catch-up budget.
        ResetLogicBudget();
        if ((!LogicBreakpointArmed && _behaviourRuntime is null && _particleHandles.Count == 0 && _separateTriggerZones.Count == 0 && _platforms.Count == 0 && !PlatformControls && !HasAutomaticMotionClip && !_hasCompletionTransitions && _logic?.HasAnimationCompletionBindings != true && _logic?.HasAnimationMarkerBindings != true && _logic?.HasTimers != true && _logic?.HasKeyBindings != true && _logic?.HasUiBindings != true && _logic?.HasMovementBindings != true && !HasGraphContactBindings && !HasGraphContactBindings3D && !HasScene3DCharacter) ||
            frameDeltaSeconds <= 1.0 / 60 || !double.IsFinite(frameDeltaSeconds))
            return UpdateSlice(frameDeltaSeconds);
        double remaining = Math.Min(frameDeltaSeconds, 5.0 / 60);
        uint steps = 0;
        ForgeUpdateResult last = default;
        for (int i = 0; i < 5 && remaining > 1e-12; i++)
        {
            double slice = Math.Min(remaining, 1.0 / 60);
            last = UpdateSlice(slice);
            steps += last.StepsExecuted;
            remaining -= slice;
            if (GameEnded || PendingScene is not null || LogicBreakpointHitThisAdvance) break;
        }
        last.StepsExecuted = steps;
        if (frameDeltaSeconds > 5.0 / 60) last.BacklogClamped = 1;
        return last;
    }

    /// <summary>Advance one input and motion sample, counting only executed simulation ticks.</summary>
    private ForgeUpdateResult UpdateSlice(double frameDeltaSeconds)
    {
        bool dispatch = !_behaviourPaused && !GameEnded && PendingScene is null;
        var result = new ForgeUpdateResult
        {
            StructSize = (uint)Marshal.SizeOf<ForgeUpdateResult>()
        };
        SyncBreakables();
        FlushMovementKeys();
        DriveBody();
        DrivePlatforms();
        ThrowIfFailed(
            ForgeNative.UpdateWorld(_engine, _world, frameDeltaSeconds, ref result),
            "Forge_UpdateWorld");
        AdvanceWorld3D(frameDeltaSeconds, result.StepsExecuted);
        _platformTick += result.StepsExecuted;
        AdvanceBehaviourEvents(result.StepsExecuted);
        AdvanceGraphInput(result.StepsExecuted);
        var moving = !GameEnded && PendingScene is null && MovePreviewObject(result.StepsExecuted);
        AdvanceSpriteAnimations(result.StepsExecuted, moving);
        CommitPlayerMotion(result.StepsExecuted, moving);
        ObserveLogicContacts(result.StepsExecuted);
        ObserveLogicContacts3D(result.StepsExecuted);
        ObserveLogicMovement(result.StepsExecuted, moving);
        ObserveLogicAnimationMarkers();
        ObserveLogicAnimationCompleted();
        AdvanceLogicTimers(result.StepsExecuted);
        if (dispatch)
        {
            DispatchBehaviourSteps(result.StepsExecuted);
            if (result.StepsExecuted != 0) SyncBreakables();
            AdvanceParticles(result.StepsExecuted);
        }
        return result;
    }

    /// <summary>
    /// Creates a native renderer for the supplied child window, returning false when this build has no bgfx backend.
    /// </summary>
    public bool TryCreateRenderer(IntPtr nativeWindowHandle, int width, int height, out string errorMessage)
    {
        ThrowIfDisposed();
        if (_rendererActive)
        {
            errorMessage = string.Empty;
            return true;
        }

        var surface = new ForgeRenderSurface
        {
            StructSize = (uint)Marshal.SizeOf<ForgeRenderSurface>(),
            Flags = 1,
            NativeDisplayHandle = IntPtr.Zero,
            NativeWindowHandle = nativeWindowHandle,
            Width = (uint)Math.Clamp(width, 1, 16384),
            Height = (uint)Math.Clamp(height, 1, 16384),
            ClearColorRgba = 0x151E28FF
        };

        var result = ForgeNative.CreateRenderer(_engine, ref surface);
        if (result == 16)
        {
            errorMessage = ReadLastError();
            return false;
        }
        ThrowIfFailed(result, "Forge_CreateRenderer");

        _rendererActive = true;
        try
        {
            _rendererBackendName = ReadRendererBackendName();
            errorMessage = string.Empty;
            return true;
        }
        catch
        {
            _ = ForgeNative.DestroyRenderer(_engine);
            _rendererActive = false;
            _rendererBackendName = null;
            throw;
        }
    }

    /// <summary>
    /// Resizes the active native renderer to match its Avalonia-hosted child window.
    /// </summary>
    public void ResizeRenderer(double width, double height)
    {
        ThrowIfDisposed();
        if (!_rendererActive || !double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
        {
            return;
        }

        var pixelWidth = (uint)Math.Clamp((int)Math.Ceiling(width), 1, 16384);
        var pixelHeight = (uint)Math.Clamp((int)Math.Ceiling(height), 1, 16384);
        ThrowIfFailed(
            ForgeNative.ResizeRenderer(_engine, pixelWidth, pixelHeight),
            "Forge_ResizeRenderer");
    }

    /// <summary>
    /// Renders the native diagnostic overlay for the active ECS World and presents one bgfx frame.
    /// </summary>
    public unsafe void RenderNativeFrame(float x, float y, float zoom, ForgeSpriteDraw[] batch, int count, SceneMeshBatch? mesh=null, ForgeCamera3D camera=default)
    {
        ThrowIfDisposed();
        if (!_rendererActive)
        {
            return;
        }

        RequireMeshAbi(mesh);
        ThrowIfFailed(ForgeNative.BeginFrame(_engine), "Forge_BeginFrame");
        try
        {
            SubmitMesh(mesh,camera);
            fixed (ForgeSpriteDraw* data = batch)
            {
                ThrowIfFailed(ForgeNative.DrawSprites(_engine, x, y, zoom, (IntPtr)data, checked((uint)count)),
                    "Forge_DrawSprites");
            }
            ThrowIfFailed(ForgeNative.RenderFrame(_engine, _world), "Forge_RenderFrame");
        }
        finally
        {
            ThrowIfFailed(ForgeNative.EndFrame(_engine), "Forge_EndFrame");
        }
    }

    private int? _nativeAbiMinor;

    /// <summary>Resolve the native ABI once without loading unavailable entry points.</summary>
    private int NativeAbiMinor() => _nativeAbiMinor ??= QueryNativeAbiMinor();

    /// <summary>Read the installed native ABI; shared by runtime and export preflight.</summary>
    internal static int QueryNativeAbiMinor()
    {
        var version = new JointAbiVersion { Size=(uint)Marshal.SizeOf<JointAbiVersion>() };
        try
        {
            return ForgeNative.GetJointApiVersion(ref version)==0 &&
                version.Size==Marshal.SizeOf<JointAbiVersion>() && version.Major==1 &&
                version.Minor<=int.MaxValue ? (int)version.Minor : 0;
        }
        catch (Exception ex) when(ex is EntryPointNotFoundException or DllNotFoundException or BadImageFormatException)
        { return 0; }
    }

    /// <summary>Submit region commands only against native ABI 1.12 or newer.</summary>
    internal unsafe void RenderNativeRegionFrame(float x,float y,float zoom,ForgeSpriteRegionDraw[] batch,int count,bool requiresMirroring=false,bool requiresAdditive=false,SceneMeshBatch? mesh=null,ForgeCamera3D camera=default)
    {
        ThrowIfDisposed();
        if(!_rendererActive) return;
        if(count<0||count>batch.Length) throw new ArgumentOutOfRangeException(nameof(count));
        int abi=NativeAbiMinor();
        if(abi<12) throw new NotSupportedException(EditorLocalization.Get("TileRegionAbi"));
        if(requiresMirroring&&abi<13) throw new NotSupportedException(EditorLocalization.Get("TileMirrorAbi"));
        if(requiresAdditive&&abi<14) throw new NotSupportedException(EditorLocalization.Get("SpriteBlendAbi"));
        RequireMeshAbi(mesh);
        ThrowIfFailed(ForgeNative.BeginFrame(_engine),"Forge_BeginFrame");
        try
        {
            SubmitMesh(mesh,camera);
            fixed(ForgeSpriteRegionDraw* data=batch)
                ThrowIfFailed(ForgeNative.DrawSpriteRegions(_engine,x,y,zoom,(IntPtr)data,(uint)count),"Forge_DrawSpriteRegions");
            ThrowIfFailed(ForgeNative.RenderFrame(_engine,_world),"Forge_RenderFrame");
        }
        finally {ThrowIfFailed(ForgeNative.EndFrame(_engine),"Forge_EndFrame");}
    }

    /// <summary>Check optional 3D ABI before opening a frame; existing 2D calls are unchanged.</summary>
    private void RequireMeshAbi(SceneMeshBatch? mesh)
    {
        if(mesh is { IsEmpty:false } && NativeAbiMinor()<15)
            throw new NotSupportedException(EditorLocalization.Get("Mesh3DAbi"));
    }

    /// <summary>Submit the scene mesh before the existing 2D overlay in the same frame.</summary>
    private unsafe void SubmitMesh(SceneMeshBatch? mesh,ForgeCamera3D camera)
    {
        if(mesh is null||mesh.IsEmpty)return;
        fixed(ForgeMeshVertex3D* vertices=mesh.Vertices)
        fixed(ushort* indices=mesh.Indices)
            ThrowIfFailed(ForgeNative.DrawMeshes3D(_engine,ref camera,(IntPtr)vertices,(uint)mesh.Vertices.Length,
                (IntPtr)indices,(uint)mesh.Indices.Length),"Forge_DrawMeshes3D");
    }

    /// <summary>Render the diagnostic mesh into the real optional native backend, with a complete frame lifetime.</summary>
    internal unsafe void RenderNativeMeshFrame(ForgeCamera3D camera, ForgeMeshVertex3D[] vertices, ushort[] indices)
    {
        ThrowIfDisposed();
        if (!_rendererActive) return;
        if (NativeAbiMinor()<15) throw new NotSupportedException(EditorLocalization.Get("Mesh3DAbi"));
        ThrowIfFailed(ForgeNative.BeginFrame(_engine),"Forge_BeginFrame");
        try
        {
            fixed (ForgeMeshVertex3D* v=vertices)
            fixed (ushort* i=indices)
                ThrowIfFailed(ForgeNative.DrawMeshes3D(_engine,ref camera,(IntPtr)v,checked((uint)vertices.Length),
                    (IntPtr)i,checked((uint)indices.Length)),"Forge_DrawMeshes3D");
            ThrowIfFailed(ForgeNative.RenderFrame(_engine,_world),"Forge_RenderFrame");
        }
        finally { ThrowIfFailed(ForgeNative.EndFrame(_engine),"Forge_EndFrame"); }
    }

    /// <summary>
    /// Uploads a straight-alpha RGBA texture before opening the frame.
    /// </summary>
    public unsafe ulong UploadSprite(uint width, uint height, byte[] rgba)
    {
        ThrowIfDisposed();
        var desc = new ForgeTextureDesc { Size = (uint)sizeof(ForgeTextureDesc), Width = width,
            Height = height, Format = 1, Flags = 0 };
        fixed (byte* data = rgba)
        {
            ThrowIfFailed(ForgeNative.CreateTexture(_engine, ref desc, (IntPtr)data, (ulong)rgba.Length,
                out var texture), "Forge_CreateTexture2D");
            return texture;
        }
    }

    /// <summary>Releases a transient texture outside the native frame, on the owning graphics thread.</summary>
    internal void ReleaseSpriteTexture(ulong texture)
    {
        ThrowIfDisposed();
        ThrowIfFailed(ForgeNative.DestroyTexture(_engine, texture), "Forge_DestroyTexture2D");
    }

    /// <summary>Releases the device and all uploaded textures.</summary>
    public void DestroyRenderer()
    {
        if (!_rendererActive || _engine == 0)
        {
            return;
        }

        ThrowIfFailed(ForgeNative.DestroyRenderer(_engine), "Forge_DestroyRenderer");
        _rendererActive = false;
        _rendererBackendName = null;
    }

    /// <summary>
    /// Reads the backend name using the ABI's bounded size-query pattern.
    /// </summary>
    private string ReadRendererBackendName()
    {
        var query = ForgeNative.GetRendererBackend(_engine, IntPtr.Zero, 0, out var requiredBytes);
        if (query != 6 || requiredBytes == 0 || requiredBytes > 256)
        {
            ThrowIfFailed(query, "Forge_GetRendererBackend(size query)");
            throw new InvalidDataException("Native renderer backend name length is invalid.");
        }

        var buffer = Marshal.AllocHGlobal(checked((int)requiredBytes));
        try
        {
            ThrowIfFailed(
                ForgeNative.GetRendererBackend(_engine, buffer, requiredBytes, out var actualBytes),
                "Forge_GetRendererBackend");
            if (actualBytes != requiredBytes)
            {
                throw new InvalidDataException("Native renderer backend name length changed during the read.");
            }
            return Marshal.PtrToStringUTF8(buffer, checked((int)actualBytes - 1))
                ?? throw new InvalidDataException("Native renderer backend name is empty.");
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Reads the current Transform2D and optional Sprite2D values from the native ECS World.
    /// </summary>
    public unsafe IReadOnlyList<RuntimeEntitySnapshot> CaptureSnapshot()
    {
        ThrowIfDisposed();
        // Preserve the last immutable frame until the first actual difference. A changed frame owns a new list.
        var previous = _snapshotFrame;
        List<RuntimeEntitySnapshot>? snapshots = null;
        int index = 0;
        // A 128-row reusable buffer bounds native crossings without assuming that sprites are static.
        // Old engine packages still use the original authoritative single-entity reads.
        Span<ulong> handles = stackalloc ulong[SnapshotBatchLimit];
        Span<int> indices = stackalloc int[SnapshotBatchLimit];
        for (int first = 0; first < _entityHandles.Count;)
        {
            int count = 0;
            while (count < SnapshotBatchLimit && first < _entityHandles.Count)
            {
                var item = _entityHandles[first];
                if (!IsConsumedPickup(item.Key))
                {
                    handles[count] = item.Value;
                    indices[count++] = first;
                }
                first++;
            }
            if (count == 0) continue;
            bool batched = TryReadSnapshotBatch(handles[..count]);
            for (int row = 0; row < count; row++)
            {
                var pair = _entityHandles[indices[row]];
                ForgeAbiTransform2D transform;
                string? path;
                if (batched)
                {
                    ref var native = ref _nativeSnapshotBatch![row];
                    transform = native.Transform;
                    if (native.PathLength > ForgeAbiSnapshot2D.PathCapacity || native.Reserved != 0 ||
                        transform.StructSize != Transform2DSize)
                        throw new InvalidDataException("Native 2D snapshot layout is invalid.");
                    fixed (byte* bytes = native.Path)
                        path = CacheSpritePath(pair.Value, new ReadOnlySpan<byte>(bytes, checked((int)native.PathLength)));
                }
                else
                {
                    transform = new ForgeAbiTransform2D { StructSize = Transform2DSize };
                    var result = ForgeNative.GetEntityTransform2D(_engine, _world, pair.Value, ref transform);
                    if (result != 0) ThrowIfFailed(result, $"Forge_GetEntityTransform2D({pair.Key})");
                    path = ReadSpriteAssetPath(pair.Value);
                }

                var pose = new ForgeTransform2D(transform.PositionX, transform.PositionY,
                    transform.RotationDegrees, transform.ScaleX, transform.ScaleY);
                bool visible = !_hiddenVisuals.Contains(pair.Key) && !_brokenIds.Contains(pair.Key);
                SceneSpritePresentation? presentation = _presentations.TryGetValue(pair.Key, out var authored) ? authored : null;
                TileSourceRect? region = _spriteAnimations.TryGetValue(pair.Value, out var cursor) ? cursor.CurrentRegion :
                    _spriteRegions.TryGetValue(pair.Key, out var staticRegion) ? staticRegion : null;
                // Every capture still reads the native ABI and current runtime presentation. Reuse an immutable
                // record only when every mutable field matches; no previous frame is modified.
                if (!_snapshotCache.TryGetValue(pair.Value, out var snapshot) || snapshot.Transform != pose ||
                    snapshot.SpriteAssetPath != path || snapshot.Visible != visible ||
                    snapshot.Presentation != presentation || snapshot.Region != region)
                {
                    snapshot = new RuntimeEntitySnapshot(pair.Key, pose, path, pair.Name, visible, presentation, region, _materialEntities.Contains(pair.Key));
                    _snapshotCache[pair.Value] = snapshot;
                }
                if (snapshots is null && (previous is null || index >= previous.Count || !ReferenceEquals(previous[index], snapshot)))
                {
                    snapshots = new List<RuntimeEntitySnapshot>(_entityHandles.Count);
                    for (int i = 0; i < index; i++) snapshots.Add(previous![i]);
                }
                snapshots?.Add(snapshot);
                index++;
            }
        }
        if (snapshots is null)
        {
            if (previous is not null && previous.Count == index) return previous;
            // A trailing consumed entity (or a new empty world) changes the length only.
            snapshots = new List<RuntimeEntitySnapshot>(index);
            for (int i = 0; i < index; i++) snapshots.Add(previous![i]);
        }
        return _snapshotFrame = new RuntimeSnapshotFrame(snapshots);
    }

    private const int SnapshotBatchLimit = 128;
    private bool _snapshotBatchSupported = true;
    private ForgeAbiSnapshot2D[]? _nativeSnapshotBatch;

    /// <summary>Reads one caller-ordered batch, falling back permanently only when the older ABI lacks the entry point.</summary>
    private unsafe bool TryReadSnapshotBatch(ReadOnlySpan<ulong> handles)
    {
        if (!_snapshotBatchSupported) return false;
        if (_nativeSnapshotBatch is null || _nativeSnapshotBatch.Length < handles.Length)
            _nativeSnapshotBatch = new ForgeAbiSnapshot2D[Math.Min(SnapshotBatchLimit, _entityHandles.Count)];
        try
        {
            fixed (ulong* ids = handles)
            fixed (ForgeAbiSnapshot2D* rows = _nativeSnapshotBatch)
                ThrowIfFailed(ForgeNative.GetSnapshot2D(_engine, _world, (IntPtr)ids, (uint)handles.Length,
                    (IntPtr)rows, (uint)_nativeSnapshotBatch.Length), "Forge_GetSnapshot2D");
            return true;
        }
        catch (EntryPointNotFoundException)
        {
            _snapshotBatchSupported = false;
            _nativeSnapshotBatch = null;
            return false;
        }
    }

    /// <summary>
    /// Reads an optional Sprite2D path in one bounded native call, avoiding per-frame unmanaged allocation.
    /// </summary>
    private unsafe string? ReadSpriteAssetPath(ulong entity)
    {
        const int Capacity = 4096;
        byte* buffer = stackalloc byte[Capacity];
        var result = ForgeNative.GetEntitySprite2D(_engine, _world, entity, (IntPtr)buffer, Capacity, out var actualBytes);
        if (result == 5)
        {
            _spritePathCache.Remove(entity);
            return null;
        }
        ThrowIfFailed(result, "Forge_GetEntitySprite2D");
        if (actualBytes == 0 || actualBytes > Capacity)
            throw new InvalidDataException("Native Sprite2D path length is invalid.");
        return CacheSpritePath(entity, new ReadOnlySpan<byte>(buffer, checked((int)actualBytes)));
    }

    /// <summary>Shares the exact UTF-8 cache between single and batched reads; no path is inferred from authoring.</summary>
    private string? CacheSpritePath(ulong entity, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            _spritePathCache.Remove(entity);
            return null;
        }
        if (_spritePathCache.TryGetValue(entity, out var cached) && bytes.SequenceEqual(cached.Bytes)) return cached.Path;
        var path = Encoding.UTF8.GetString(bytes);
        if (!ForgeSceneSprite2D.IsValidAssetPath(path)) path = null;
        _spritePathCache[entity] = (bytes.ToArray(), path);
        return path;
    }

    /// <summary>
    /// Pauses or resumes the native World without discarding its current state.
    /// </summary>
    public void SetPaused(bool paused)
    {
        ThrowIfDisposed();
        ThrowIfFailed(
            ForgeNative.SetWorldPaused(_engine, _world, paused ? (byte)1 : (byte)0),
            "Forge_SetWorldPaused");
        PauseWorld3D(paused);
        _behaviourPaused = paused;
        if(!paused){ClearPreviewTrialPoseHistory();ClearPreviewTrialAppearanceHistory();ClearPreviewTrialLightingHistory();}
        _sceneAudio?.SetPaused(paused);
    }

    /// <summary>
    /// Executes one fixed simulation step while the World is paused.
    /// </summary>
    public void Step()
    {
        ThrowIfDisposed();
        ClearPreviewTrialPoseHistory();ClearPreviewTrialAppearanceHistory();ClearPreviewTrialLightingHistory();
        BeginLogicBreakpointAdvance();
        bool dispatch = !GameEnded && PendingScene is null;
        ResetLogicBudget();
        SyncBreakables();
        FlushMovementKeys();
        DriveBody();
        DrivePlatforms();
        ThrowIfFailed(ForgeNative.StepWorld(_engine, _world), "Forge_StepWorld");
        StepWorld3D();
        _platformTick++;
        AdvanceBehaviourEvents(1);
        AdvanceGraphInput(1);
        var moving = !GameEnded && PendingScene is null && MovePreviewObject(1);
        AdvanceSpriteAnimations(1, moving);
        CommitPlayerMotion(1, moving);
        ObserveLogicContacts(1);
        ObserveLogicContacts3D(1);
        ObserveLogicMovement(1, moving);
        ObserveLogicAnimationMarkers();
        ObserveLogicAnimationCompleted();
        AdvanceLogicTimers(1);
        if (dispatch)
        {
            DispatchBehaviourSteps(1);
            SyncBreakables();
            AdvanceParticles(1);
        }
    }

    /// <summary>
    /// Destroys the native World and shuts down the EngineHost session exactly once.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        // Script cleanup must precede World destruction so OnDisable/OnDestroy can still read live identities.
        _behaviourRuntime?.Dispose();
        _entityIndex.Clear();
        _snapshotCache.Clear();
        _spritePathCache.Clear();
        _snapshotFrame = null;
        _painterOrder.Clear();
        if (_rendererActive && _engine != 0)
        {
            // Engine shutdown also owns renderer teardown if the native child host is closing concurrently.
            _ = ForgeNative.DestroyRenderer(_engine);
            _rendererActive = false;
            _rendererBackendName = null;
        }

        _sceneAudio?.Dispose();
        _sceneAudio = null;
        ReleaseWorld3D();
        _disposed = true;
        if (_world != 0 && _engine != 0)
        {
            _ = ForgeNative.DestroyWorld(_engine, _world);
            _world = 0;
        }

        if (_engine != 0)
        {
            _ = ForgeNative.Shutdown(_engine);
            _engine = 0;
        }
    }

    /// <summary>
    /// Rejects calls after disposal before entering the native ABI.
    /// </summary>
    private void ThrowIfDisposed()
    {
        if (_disposed || _engine == 0 || _world == 0)
        {
            throw new ObjectDisposedException(nameof(EngineRuntimeService));
        }
    }

    /// <summary>
    /// Converts a non-success ABI result into an exception containing the native thread-local diagnostic.
    /// </summary>
    private static void ThrowIfFailed(uint result, string operation)
    {
        if (result != 0)
        {
            throw new InvalidOperationException($"{operation} failed ({result}): {ReadLastError()}");
        }
    }

    /// <summary>
    /// Copies the calling thread's last ABI error into a managed string.
    /// </summary>
    private static string ReadLastError()
    {
        var query = ForgeNative.GetLastError(IntPtr.Zero, 0, out var requiredBytes);
        if (query != 6 || requiredBytes == 0 || requiredBytes > 64 * 1024)
        {
            return "No bounded native error text is available.";
        }

        var buffer = Marshal.AllocHGlobal(checked((int)requiredBytes));
        try
        {
            var result = ForgeNative.GetLastError(buffer, requiredBytes, out _);
            return result == 0
                ? Marshal.PtrToStringUTF8(buffer) ?? "Native error text is empty."
                : "Native error text could not be copied.";
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Resolves forge_abi from the published app directory, an explicit environment path or a local native build manifest.
    /// </summary>
    private static IntPtr ResolveNativeLibrary(
        string libraryName,
        Assembly assembly,
        DllImportSearchPath? searchPath)
    {
        if (!string.Equals(libraryName, "forge_abi", StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }

        var explicitPath = Environment.GetEnvironmentVariable("FORGE_ABI_LIBRARY_PATH");
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
        {
            return NativeLibrary.Load(explicitPath);
        }

        var libraryFileName = OperatingSystem.IsWindows()
            ? "forge_abi.dll"
            : OperatingSystem.IsMacOS() ? "libforge_abi.dylib" : "libforge_abi.so";
        var packagedPath = Path.Combine(AppContext.BaseDirectory, libraryFileName);
        if (File.Exists(packagedPath))
        {
            return NativeLibrary.Load(packagedPath);
        }

        if (OperatingSystem.IsWindows())
        {
            var enginePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Engine", libraryFileName));
            if (File.Exists(enginePath))
            {
                return NativeLibrary.Load(enginePath);
            }
        }

        var repositoryRoot = FindRepositoryRoot();
        if (repositoryRoot is not null)
        {
            var manifests = new[]
            {
                Path.Combine(repositoryRoot, "out", "build", "windows-msvc", "forge_abi_shared_path.txt"),
                Path.Combine(repositoryRoot, "out", "build", "linux-gcc", "forge_abi_shared_path.txt")
            };
            foreach (var manifest in manifests)
            {
                if (!File.Exists(manifest))
                {
                    continue;
                }

                var nativePath = File.ReadAllText(manifest).Trim();
                if (File.Exists(nativePath))
                {
                    return NativeLibrary.Load(nativePath);
                }
            }
        }

        throw new DllNotFoundException(
            $"Could not locate {libraryFileName}. Download the self-contained editor package or build forge_abi_shared with scripts/run-editor.ps1.");
    }

    /// <summary>
    /// Walks upward from the app base directory to locate a Project Forge source checkout.
    /// </summary>
    private static string? FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "CMakeLists.txt")) &&
                Directory.Exists(Path.Combine(directory.FullName, "engine", "native", "abi")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}

/// <summary>
/// Mirrors the platform-neutral ABI surface descriptor used to bind a native child window.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeRenderSurface
{
    internal uint StructSize;
    internal uint Flags;
    internal IntPtr NativeDisplayHandle;
    internal IntPtr NativeWindowHandle;
    internal uint Width;
    internal uint Height;
    internal uint ClearColorRgba;
}

/// <summary>
/// Mirrors the fixed-width native forge.transform2d component structure.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeAbiTransform2D
{
    internal uint StructSize;
    internal double PositionX;
    internal double PositionY;
    internal double RotationDegrees;
    internal double ScaleX;
    internal double ScaleY;
}

/// <summary>ABI 1.30: caller-owned 568-byte 2D presentation row with bounded UTF-8 path.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ForgeAbiSnapshot2D
{
    internal const int PathCapacity = 512;
    internal ForgeAbiTransform2D Transform;
    internal uint PathLength, Reserved;
    internal fixed byte Path[PathCapacity];
}

/// <summary>
/// Mirrors the fixed-width public ABI version structure.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeApiVersion
{
    internal uint StructSize;
    internal uint AbiMajor;
    internal uint AbiMinor;
    internal uint EngineMajor;
    internal uint EngineMinor;
    internal uint EnginePatch;
}

/// <summary>
/// Mirrors the borrowed UTF-8 EngineHost configuration structure.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeHostConfig
{
    internal uint StructSize;
    internal uint Flags;
    internal IntPtr ProjectRootUtf8;
    internal uint ProjectRootLength;
    internal IntPtr DiagnosticsPathUtf8;
    internal uint DiagnosticsPathLength;
}

/// <summary>
/// Mirrors the fixed-width native World creation configuration.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeWorldConfig
{
    internal uint StructSize;
    internal uint WorldKind;
    internal double FixedDeltaSeconds;
    internal uint MaxSubsteps;
    internal double TimeScale;
    internal uint Flags;
}

/// <summary>
/// Mirrors the fixed-width result returned by one native World update.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeUpdateResult
{
    internal uint StructSize;
    internal uint StepsExecuted;
    internal byte BacklogClamped;
    internal byte Reserved0;
    internal byte Reserved1;
    internal byte Reserved2;
    internal double InterpolationAlpha;
}

/// <summary>
/// Declares source-generated Cdecl imports for the native Forge ABI.
/// </summary>
internal static partial class ForgeNative
{
    /// <summary>Initializes an EngineHost session.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_Initialize")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint Initialize(ref ForgeHostConfig config, out ulong engine);

    /// <summary>Shuts down an EngineHost session.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_Shutdown")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint Shutdown(ulong engine);

    /// <summary>Creates the optional native renderer for a caller-owned child window.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateRenderer")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateRenderer(ulong engine, ref ForgeRenderSurface surface);

    /// <summary>Releases the native renderer while retaining the Engine session.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyRenderer")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyRenderer(ulong engine);

    /// <summary>Resizes the native renderer backbuffer.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_ResizeRenderer")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ResizeRenderer(ulong engine, uint width, uint height);

    /// <summary>Queries the active renderer backend name.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetRendererBackend")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetRendererBackend(ulong engine, IntPtr buffer, uint capacityBytes, out uint requiredBytes);

    /// <summary>Begins a native render frame.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_BeginFrame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint BeginFrame(ulong engine);

    /// <summary>Uploads the pixels synchronously to a device-owned texture.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateTexture2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateTexture(ulong engine, ref ForgeTextureDesc desc, IntPtr pixels,
        ulong bytes, out ulong handle);

    /// <summary>Destroys a device-owned texture after its frame has ended.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyTexture2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyTexture(ulong engine, ulong texture);

    /// <summary>Submits a borrowed array of sprite commands.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DrawSprites")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DrawSprites(ulong engine, float x, float y, float zoom, IntPtr sprites, uint count);

    /// <summary>Submits a borrowed array of ABI 1.12 sprite region commands.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_DrawSpriteRegions")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint DrawSpriteRegions(ulong engine,float x,float y,float zoom,IntPtr sprites,uint count);

    /// <summary>Submits ABI 1.15 borrowed opaque triangles and a perspective camera.</summary>
    [LibraryImport("forge_abi",EntryPoint="Forge_DrawMeshes3D")]
    [UnmanagedCallConv(CallConvs=new[]{typeof(CallConvCdecl)})]
    internal static partial uint DrawMeshes3D(ulong engine, ref ForgeCamera3D camera, IntPtr vertices, uint vertexCount,
        IntPtr indices, uint indexCount);

    /// <summary>Submits the selected World's native diagnostic frame.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_RenderFrame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint RenderFrame(ulong engine, ulong world);

    /// <summary>Ends and presents the active native frame.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_EndFrame")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint EndFrame(ulong engine);

    /// <summary>Creates a fixed-step ECS World.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateWorld(ulong engine, ref ForgeWorldConfig config, out ulong world);

    /// <summary>Destroys an ECS World.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyWorld(ulong engine, ulong world);

    /// <summary>Advances a World using its bounded fixed-step runner.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_UpdateWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint UpdateWorld(ulong engine, ulong world, double frameDeltaSeconds, ref ForgeUpdateResult result);

    /// <summary>Replaces an entity's native Transform2D component.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetEntityTransform2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetEntityTransform2D(ulong engine, ulong world, ulong entity, ref ForgeAbiTransform2D transform);

    /// <summary>Adds or replaces an entity's project-relative Sprite2D asset path.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetEntitySprite2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetEntitySprite2D(ulong engine, ulong world, ulong entity, IntPtr assetPathUtf8, uint assetPathLength);

    /// <summary>Reads an entity's native Transform2D component.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetSnapshot2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetSnapshot2D(ulong engine, ulong world, IntPtr entities, uint count, IntPtr rows, uint capacity);

    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntityTransform2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntityTransform2D(ulong engine, ulong world, ulong entity, ref ForgeAbiTransform2D transform);

    /// <summary>Copies an entity's optional project-relative Sprite2D asset path.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntitySprite2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntitySprite2D(ulong engine, ulong world, ulong entity, IntPtr buffer, uint capacity, out uint requiredBytes);

    /// <summary>Pauses or resumes a World.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_SetWorldPaused")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint SetWorldPaused(ulong engine, ulong world, byte paused);

    /// <summary>Executes one fixed step while the World is paused.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_StepWorld")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint StepWorld(ulong engine, ulong world);

    /// <summary>Creates an ECS entity with a supplied UUID.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_CreateEntity")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint CreateEntity(ulong engine, ulong world, IntPtr entityUuidOrNull, out ulong entity);

    /// <summary>Destroys one ECS entity.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_DestroyEntity")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint DestroyEntity(ulong engine, ulong world, ulong entity);

    /// <summary>Copies an entity's stable UUID.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetEntityUuid")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetEntityUuid(ulong engine, ulong world, ulong entity, IntPtr outEntityUuid);

    /// <summary>Queries the native thread's last error text.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetLastError")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint GetLastError(IntPtr buffer, ulong capacity, out ulong requiredBytes);
}

/// <summary>
/// Immutable scene object state read back from the native ECS World for runtime presentation.
/// </summary>
internal sealed record RuntimeEntitySnapshot(Guid Id, ForgeTransform2D Transform, string? SpriteAssetPath, string Name, bool Visible = true, SceneSpritePresentation? Presentation = null, TileSourceRect? Region = null, bool HasMaterial = false);

/// <summary>Immutable runtime frame, owning a list that is never exposed or modified after publication.</summary>
internal sealed class RuntimeSnapshotFrame(List<RuntimeEntitySnapshot> items) : IReadOnlyList<RuntimeEntitySnapshot>
{
    public int Count => items.Count;
    public RuntimeEntitySnapshot this[int index] => items[index];
    public IEnumerator<RuntimeEntitySnapshot> GetEnumerator() => items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}


/// <summary>Native ABI 1.3 sprite command with a 40-byte stride.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeSpriteDraw
{
    internal ulong Texture;
    internal float X, Y, Width, Height, Degrees;
    internal int Layer;
    internal uint Rgba, Flags;
}

/// <summary>Native ABI 1.12 region extension; legacy sprite layout remains unchanged.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeSpriteRegionDraw
{
    internal ForgeSpriteDraw Sprite;
    internal float U0,V0,U1,V1;

    /// <summary>Use the exact source region, or unchanged full-image UVs.</summary>
    internal static ForgeSpriteRegionDraw Create(ForgeSpriteDraw sprite,TileSourceRect? source,PixelSize pixels)
    {
        var uv=source?.ToUv(pixels)??(0f,0f,1f,1f);
        return new(){Sprite=sprite,U0=uv.Item1,V0=uv.Item2,U1=uv.Item3,V1=uv.Item4};
    }
}

/// <summary>Native RGBA8 upload descriptor.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeTextureDesc
{
    internal uint Size, Width, Height, Format, Flags;
}
