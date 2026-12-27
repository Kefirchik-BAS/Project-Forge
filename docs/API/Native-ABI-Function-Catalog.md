# Native ABI Function Catalog

**Версия:** Draft 0.1.0  
**Статус:** Proposed contract — requires cross-document review before ABI freeze  
**Связанные документы:** Native ABI Specification, Native Core Specification, Engine Host Specification, Managed Runtime Specification, TDD 1.2.

## 1. ABI conventions

- ABI major/minor baseline: 1.15 (optional native Physics 2D contact and sensor snapshots, segment and area queries, distance joints and normalized sprite texture-region drawing and per-axis UV mirroring and additive sprite blending and opaque indexed 3D mesh submission; previous exports unchanged).
- Calling convention: C ABI, `cdecl` on Windows and platform C calling convention elsewhere.
- All exported functions use `FORGE_API` and `FORGE_CALL`; declarations are inside an `extern "C"` guard when compiled as C++.
- Every function returns `ForgeResult`; no exception crosses the boundary.
- Every pointer parameter is either required or explicitly nullable; borrowed input memory remains valid only for the duration of the call unless a function states otherwise.
- `FORGE_API` exports/imports the symbol according to `FORGE_BUILDING_ENGINE`; `FORGE_CALL` is `__cdecl` on Windows and the platform C convention elsewhere.
- Every output parameter is written only on success, except documented size-query/error outputs.
- Structs begin with `struct_size`; unknown trailing fields are ignored only when the negotiated ABI minor permits it.
- UTF-8 strings use explicit byte lengths. Input paths reject embedded NUL, absolute/device/UNC paths and traversal outside the authorized project root.
- Handles are opaque 64-bit values. Callers must not construct, inspect or persist them.
- Thread affinity and concurrency safety are documented independently.

### 1.1 Export and calling-convention macros

```c
#if defined(_WIN32)
  #if defined(FORGE_BUILDING_ENGINE)
    #define FORGE_API __declspec(dllexport)
  #else
    #define FORGE_API __declspec(dllimport)
  #endif
  #define FORGE_CALL __cdecl
#else
  #define FORGE_API __attribute__((visibility("default")))
  #define FORGE_CALL
#endif

#ifdef __cplusplus
extern "C" {
#endif
/* exported declarations */
#ifdef __cplusplus
}
#endif
```

## 2. Stable primitive types and constants

```c
typedef uint32_t ForgeResult;
typedef uint64_t ForgeEngineHandle;
typedef uint64_t ForgeWorldHandle;
typedef uint64_t ForgeEntityHandle;
typedef uint64_t ForgeOperationId;
typedef uint64_t ForgeComponentTypeId;
typedef uint64_t ForgeBufferToken;
typedef uint64_t ForgeTextureHandle;

#define FORGE_OK                    ((ForgeResult)0)
#define FORGE_ENGINE_STATE_INITIALIZING ((uint32_t)1)
#define FORGE_ENGINE_STATE_READY        ((uint32_t)2)
#define FORGE_ENGINE_STATE_SHUTTING_DOWN ((uint32_t)3)
#define FORGE_ENGINE_STATE_SHUTDOWN     ((uint32_t)4)
#define FORGE_ENGINE_STATE_FAILED       ((uint32_t)5)
#define FORGE_OPERATION_QUEUED          ((uint32_t)1)
#define FORGE_OPERATION_RUNNING         ((uint32_t)2)
#define FORGE_OPERATION_SUCCEEDED       ((uint32_t)3)
#define FORGE_OPERATION_FAILED          ((uint32_t)4)
#define FORGE_OPERATION_CANCELLED       ((uint32_t)5)
#define FORGE_INVALID_ARGUMENT      ((ForgeResult)1)
#define FORGE_INVALID_STATE         ((ForgeResult)2)
#define FORGE_UNSUPPORTED_VERSION  ((ForgeResult)3)
#define FORGE_INVALID_HANDLE        ((ForgeResult)4)
#define FORGE_NOT_FOUND             ((ForgeResult)5)
#define FORGE_BUFFER_TOO_SMALL      ((ForgeResult)6)
#define FORGE_PERMISSION_DENIED     ((ForgeResult)7)
#define FORGE_TIMEOUT               ((ForgeResult)8)
#define FORGE_CANCELLED             ((ForgeResult)9)
#define FORGE_OUT_OF_MEMORY         ((ForgeResult)10)
#define FORGE_IO_ERROR              ((ForgeResult)11)
#define FORGE_BACKEND_ERROR         ((ForgeResult)12)
#define FORGE_RESOURCE_EXHAUSTED    ((ForgeResult)13)
#define FORGE_CONFLICT              ((ForgeResult)14)
#define FORGE_INTERNAL_ERROR        ((ForgeResult)15)
#define FORGE_UNSUPPORTED           ((ForgeResult)16)
```

Numeric values are permanent and never reused. Additional codes are appended; meanings are never changed. Human-readable messages are diagnostic text, not machine contracts.

## 3. Struct layouts

```c
typedef struct ForgeUuid {
    uint8_t bytes[16];
} ForgeUuid;

typedef struct ForgeApiVersion {
    uint32_t struct_size;
    uint32_t abi_major;
    uint32_t abi_minor;
    uint32_t engine_major;
    uint32_t engine_minor;
    uint32_t engine_patch;
} ForgeApiVersion;

typedef struct ForgeHostConfig {
    uint32_t struct_size;
    uint32_t flags;
    const char* project_root_utf8;
    uint32_t project_root_length;
    const char* diagnostics_path_utf8;
    uint32_t diagnostics_path_length;
} ForgeHostConfig;

typedef struct ForgeTransform2D {
    uint32_t struct_size;
    double position_x;
    double position_y;
    double rotation_degrees;
    double scale_x;
    double scale_y;
} ForgeTransform2D;

typedef struct ForgeTexture2DDesc {
    uint32_t struct_size;
    uint32_t width;
    uint32_t height;
    uint32_t format;              /* FORGE_TEXTURE_FORMAT_RGBA8 */
    uint32_t flags;               /* must be 0 in ABI 1.2 */
} ForgeTexture2DDesc;

#define FORGE_TEXTURE_FORMAT_RGBA8 ((uint32_t)1)

typedef struct ForgeRenderSurface {
    uint32_t struct_size;
    uint32_t flags;               /* FORGE_RENDER_SURFACE_VSYNC */
    void* native_display_handle;  /* X11 Display* on Linux; null on Windows */
    void* native_window_handle;   /* HWND on Windows, X11 Window encoded as pointer on Linux */
    uint32_t width;
    uint32_t height;
    uint32_t clear_color_rgba;
} ForgeRenderSurface;

typedef struct ForgeWorldConfig {
    uint32_t struct_size;
    uint32_t world_kind;          /* 1 = 2D, 2 = 3D */
    double fixed_delta_seconds;   /* finite, > 0 */
    uint32_t max_substeps;        /* bounded, > 0 */
    double time_scale;            /* finite, >= 0 */
    uint32_t flags;               /* must be 0 in ABI 1.2 */
} ForgeWorldConfig;

typedef struct ForgeUpdateResult {
    uint32_t struct_size;
    uint32_t steps_executed;
    uint8_t backlog_clamped;
    uint8_t reserved[3];
    double interpolation_alpha;   /* [0, 1] */
} ForgeUpdateResult;

typedef struct ForgeOperationInfo {
    uint32_t struct_size;
    uint32_t state;               /* 1 queued, 2 running, 3 succeeded, 4 failed, 5 cancelled */
    ForgeResult result;
    uint8_t cancellable;
    uint8_t reserved[3];
    float progress;               /* [0, 1], advisory */
    ForgeUuid diagnostic_id;
} ForgeOperationInfo;

typedef struct ForgeBuffer {
    uint32_t struct_size;
    const uint8_t* data;
    uint64_t size;
    ForgeBufferToken buffer_token;
} ForgeBuffer;
```

UUID byte order is RFC 9562/network byte order. JSON form is the canonical hyphenated UUID string. `ForgeWorldConfig.world_kind` is 1 for 2D and 2 for 3D; 2.5D projects use a 3D world with the project's declared camera/plane convention. Unknown nonzero flags are rejected in ABI 1.0.

## 4. Exported function declarations

```c
#ifdef __cplusplus
extern "C" {
#endif

FORGE_API ForgeResult FORGE_CALL Forge_GetApiVersion(ForgeApiVersion* out_version);

FORGE_API ForgeResult FORGE_CALL Forge_GetLastError(
    char* buffer_utf8,
    uint64_t capacity_bytes,
    uint64_t* out_required_bytes);

FORGE_API ForgeResult FORGE_CALL Forge_GetDiagnosticId(ForgeUuid* out_diagnostic_id);

FORGE_API ForgeResult FORGE_CALL Forge_Initialize(
    const ForgeHostConfig* config,
    ForgeEngineHandle* out_engine);

FORGE_API ForgeResult FORGE_CALL Forge_Shutdown(ForgeEngineHandle engine);

FORGE_API ForgeResult FORGE_CALL Forge_GetEngineState(
    ForgeEngineHandle engine,
    uint32_t* out_state);

FORGE_API ForgeResult FORGE_CALL Forge_CreateWorld(
    ForgeEngineHandle engine,
    const ForgeWorldConfig* config,
    ForgeWorldHandle* out_world);

FORGE_API ForgeResult FORGE_CALL Forge_DestroyWorld(
    ForgeEngineHandle engine,
    ForgeWorldHandle world);

FORGE_API ForgeResult FORGE_CALL Forge_UpdateWorld(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    double frame_delta_seconds,
    ForgeUpdateResult* out_result);

FORGE_API ForgeResult FORGE_CALL Forge_StepWorld(
    ForgeEngineHandle engine,
    ForgeWorldHandle world);

FORGE_API ForgeResult FORGE_CALL Forge_LoadScene(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    const ForgeUuid* scene_asset_id,
    uint32_t flags,
    ForgeOperationId* out_operation_id);

FORGE_API ForgeResult FORGE_CALL Forge_SaveScene(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    const char* destination_utf8,
    uint32_t destination_length,
    ForgeOperationId* out_operation_id);

FORGE_API ForgeResult FORGE_CALL Forge_CreateEntity(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    const ForgeUuid* entity_uuid_or_null,
    ForgeEntityHandle* out_entity);

FORGE_API ForgeResult FORGE_CALL Forge_DestroyEntity(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity);

FORGE_API ForgeResult FORGE_CALL Forge_GetEntityUuid(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity,
    ForgeUuid* out_entity_uuid);

FORGE_API ForgeResult FORGE_CALL Forge_GetComponentData(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity,
    ForgeComponentTypeId component_type_id,
    uint8_t* output_data,
    uint64_t capacity_bytes,
    uint64_t* out_required_bytes);

FORGE_API ForgeResult FORGE_CALL Forge_SetComponentData(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity,
    ForgeComponentTypeId component_type_id,
    const uint8_t* input_data,
    uint64_t input_size_bytes);

FORGE_API ForgeResult FORGE_CALL Forge_SetEntityTransform2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgeTransform2D* transform);

FORGE_API ForgeResult FORGE_CALL Forge_GetEntityTransform2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeTransform2D* out_transform);

FORGE_API ForgeResult FORGE_CALL Forge_SetEntitySprite2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const char* asset_path_utf8, uint32_t asset_path_length);

FORGE_API ForgeResult FORGE_CALL Forge_GetEntitySprite2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    char* buffer, uint32_t capacity, uint32_t* required_bytes);

FORGE_API ForgeResult FORGE_CALL Forge_SetWorldPaused(
    ForgeEngineHandle engine, ForgeWorldHandle world, uint8_t paused);

FORGE_API ForgeResult FORGE_CALL Forge_CreateTexture2D(
    ForgeEngineHandle engine,
    const ForgeTexture2DDesc* desc,
    const uint8_t* pixels,
    uint64_t pixel_bytes,
    ForgeTextureHandle* out_texture);

FORGE_API ForgeResult FORGE_CALL Forge_DestroyTexture2D(
    ForgeEngineHandle engine,
    ForgeTextureHandle texture);

FORGE_API ForgeResult FORGE_CALL Forge_CreateRenderer(ForgeEngineHandle engine, const ForgeRenderSurface* surface);
FORGE_API ForgeResult FORGE_CALL Forge_DestroyRenderer(ForgeEngineHandle engine);
FORGE_API ForgeResult FORGE_CALL Forge_ResizeRenderer(ForgeEngineHandle engine, uint32_t width, uint32_t height);
FORGE_API ForgeResult FORGE_CALL Forge_GetRendererBackend(ForgeEngineHandle engine, char* buffer_utf8, uint32_t capacity_bytes, uint32_t* out_required_bytes);

FORGE_API ForgeResult FORGE_CALL Forge_BeginFrame(ForgeEngineHandle engine);

FORGE_API ForgeResult FORGE_CALL Forge_RenderFrame(
    ForgeEngineHandle engine,
    ForgeWorldHandle world);

FORGE_API ForgeResult FORGE_CALL Forge_EndFrame(ForgeEngineHandle engine);

FORGE_API ForgeResult FORGE_CALL Forge_GetOperationInfo(
    ForgeEngineHandle engine,
    ForgeOperationId operation_id,
    ForgeOperationInfo* out_info);

FORGE_API ForgeResult FORGE_CALL Forge_CancelOperation(
    ForgeEngineHandle engine,
    ForgeOperationId operation_id);

FORGE_API ForgeResult FORGE_CALL Forge_GetDiagnosticReport(
    ForgeEngineHandle engine,
    const ForgeUuid* diagnostic_id,
    ForgeBuffer* out_report_utf8_json);

FORGE_API ForgeResult FORGE_CALL Forge_ReleaseBuffer(
    ForgeEngineHandle engine,
    ForgeBufferToken buffer_token);

#ifdef __cplusplus
}
#endif
```

## 5. Function semantics

| Function group | Contract |
|---|---|
| Version/diagnostics | `Forge_GetApiVersion` is process-independent and does not require Engine initialization. The caller sets `out_version->struct_size`; undersized output returns BUFFER_TOO_SMALL without modifying the structure, and a larger caller structure receives only the known prefix. ABI version is 1.2; initial engine version is 0.1.0. Last error text and diagnostic UUID are thread-local and persist until the next ABI failure on that thread; successful calls do not clear them. `Forge_GetLastError` reports required bytes including the trailing NUL; a null buffer with zero capacity is a size query and returns BUFFER_TOO_SMALL without replacing the stored error. `Forge_GetDiagnosticId` returns NOT_FOUND when the calling thread has no prior ABI error; diagnostic IDs use RFC 9562 UUIDv7 layout and are correlation identifiers, not security tokens. |
| Engine lifecycle | `Forge_Initialize` creates one active Engine session per process. `Forge_Shutdown` is idempotent for that session; when a renderer is active, shutdown must also be invoked from its graphics API owner thread. After shutdown, only API version, last error, diagnostic ID queries and repeated `Forge_Shutdown` are permitted; all other engine-bound calls return INVALID_STATE. |
| World lifecycle | World configuration is validated before publication. SetWorldPaused toggles pause without discarding accumulated simulation state. Update rejects negative/non-finite delta; fixed-step work is bounded by max_substeps and reports whether backlog was clamped. Step advances exactly one fixed tick. |
| Scene | Load/save are asynchronous and return an operation ID. The caller polls with `Forge_GetOperationInfo`; cancellation is cooperative. Scene save destination is a normalized project-relative virtual path. |
| Transform2D/Sprite2D | Transform2D reads/writes finite position, rotation and scale values; Sprite2D accepts only validated project-relative PNG/JPEG paths under Assets/Sprites. Output path queries use an explicit required byte count and never write partial output. |
| Entity | A null UUID asks the host to generate a stable UUID. A supplied duplicate UUID returns CONFLICT. Destroy invalidates the entity handle and all subsequent stale uses return INVALID_HANDLE. |
| Component data | Payload is versioned serialized data, never native component memory. Size query uses null output and zero capacity. BUFFER_TOO_SMALL reports required bytes and writes no partial payload. Set validates component schema and payload size before mutation. |
| Texture resources | CreateTexture2D accepts tightly packed caller-owned RGBA8 pixels and copies them before returning. Dimensions are 1..16384, upload size is capped at 256 MiB, and uploads/releases require the renderer owner thread between frames. Handles are opaque and Engine-scoped; identifiers are process-unique and never reused, including after renderer destruction/recreation. Stale/unknown release returns NOT_FOUND. Shutdown releases any remaining textures. |
| Frame | BeginFrame/RenderFrame/EndFrame must be called in that order for an explicit frame. Rendering uses the active renderer; renderer initialization is optional; builds without the bgfx backend return FORGE_UNSUPPORTED. When available, CreateRenderer binds a caller-owned native surface; ResizeRenderer updates its swap chain; BeginFrame/RenderFrame/EndFrame must run on the renderer owner thread. The current RenderFrame emits a native diagnostic overlay only; sprite drawing is not implemented yet. |
| Diagnostics buffer | Diagnostic report is UTF-8 JSON owned by Forge. Its pointer remains valid until ReleaseBuffer or Shutdown. Caller must not free it with CRT/free/delete. |

`Forge_LoadScene.flags` must be zero in ABI 1.0. Future behavior is added through negotiated flags or a new function; unknown flags are rejected.

## 6. Thread affinity and concurrency baseline

| Function(s) | Affinity | Concurrency |
|---|---|---|
| GetApiVersion, GetLastError, GetDiagnosticId | AnyThread | ThreadSafe |
| Initialize, Shutdown, GetEngineState | EngineThread | SerializedByEngine |
| Create/DestroyWorld, UpdateWorld | EngineThread | SerializedByEngine |
| StepWorld, SetWorldPaused, Create/DestroyEntity, GetEntityUuid, Get/SetEntityTransform2D, Get/SetEntitySprite2D, Get/SetComponentData | SimulationThread | WorldLocked |
| Create/DestroyRenderer, ResizeRenderer, GetRendererBackend, BeginFrame, RenderFrame, EndFrame, Create/DestroyTexture2D | RenderThread | SerializedByEngine |
| LoadScene, SaveScene, GetOperationInfo, CancelOperation, GetDiagnosticReport, ReleaseBuffer | EngineThread | SerializedByEngine |

The Engine Host is responsible for dispatching work to the declared thread. Wrong-thread calls return INVALID_STATE and create a diagnostic. The ABI does not silently marshal calls or block an unrelated caller thread.

## 7. Buffer and operation lifetime

- Input pointers are borrowed until the function returns; the host never retains them.
- Caller-provided output buffers remain caller-owned.
- Forge-owned buffers are released only through `Forge_ReleaseBuffer`; token 0 is invalid.
- Shutdown invalidates all outstanding buffer tokens and operation IDs.
- Operation IDs are unique within one Engine session; they are not persistent project identifiers.
- A completed operation remains queryable until session shutdown or documented retention expiry.
- Cancellation request acceptance does not mean the operation has already stopped; callers query final state.

## 8. Error output rules

- On success, output structs are fully initialized, including reserved fields.
- On failure, output handles/IDs are set to zero when the output pointer itself is valid.
- `Forge_GetLastError` is replaced by the next ABI error on the same thread.
- Diagnostic IDs are stable UUIDs within the diagnostic store lifetime.
- No error message contains API keys, secret values or unredacted project file contents.

## 9. Required ABI contract tests

- Compile the header as C and C++ on every target compiler.
- Assert sizeof/alignof/offsetof for every public struct.
- Verify result-code numeric values and enum ranges.
- Test null/short/oversized buffers and UTF-8 boundaries.
- Test stale/wrong-type handles and duplicate entity UUID.
- Test wrong-thread calls and declared concurrency behavior.
- Test shutdown idempotency, post-shutdown API allowlist and buffer invalidation.
- Test scene operation query/cancel/disconnect semantics.
- Test no partial component mutation on invalid payload or BUFFER_TOO_SMALL.
- Run a managed P/Invoke source-generated interop smoke test.

## 10. Review status and unresolved details

This catalog is a proposed Draft 0.1.0 contract, not a released ABI. Before approval:
- validate every function against Engine Host and Managed Runtime lifecycle;
- confirm the fixed-step and frame ownership model;
- define the exact maximum string/payload sizes and operation retention policy;
- confirm whether all functions need to be exported in the first vertical slice or may be split into feature-negotiated groups;
- generate and compile a C header only after TDD approval and separate implementation authorization.

## 11. Current implementation boundary

The source-controlled C header is implemented at engine/native/abi/include/forge/abi/forge_abi.h and is compiled by both C11 and C++20 layout tests. The shared forge_abi library defines 27 of the 35 declared ABI functions: version/diagnostics, Engine lifecycle, World lifecycle/update/pause, Entity lifecycle/UUID, Transform2D/Sprite2D component access, renderer lifecycle/frame, and RGBA8 texture resource functions. Eight declared functions remain pending: LoadScene, SaveScene, GetComponentData, SetComponentData, GetOperationInfo, CancelOperation, GetDiagnosticReport and ReleaseBuffer. The complete managed game/runtime wrapper also remains pending. The catalog remains a draft contract, not a released stable SDK. The shared forge_abi library and a .NET 10 source-generated P/Invoke lifecycle smoke probe are implemented and CI-verified.

Windows 2022 and Ubuntu 24.04 CI run #703 passed the native C/C++ ABI layout tests and all 16 native CTest targets on both platforms.

### Forge_DrawSprites (ABI 1.3)

Вызывается между Forge_BeginFrame и Forge_EndFrame в потоке владельца. Камера задаётся центром и положительным масштабом. Массив ForgeSpriteDraw (40 байт на элемент, flags = 0) заимствуется на время вызова. Максимум 4096 элементов. Порядок внутри слоя стабилен, поворот в градусах по часовой стрелке, цвет 0xRRGGBBAA с непреумноженной альфой. Без bgfx возвращается FORGE_UNSUPPORTED.


### Forge_DrawSpriteRegions (ABI 1.12)

Same borrowed batch, camera, active renderer thread, 4096 limit and stable layering as Forge_DrawSprites. The 56-byte ForgeSpriteRegionDraw contains the unchanged 40-byte ForgeSpriteDraw plus normalized finite UV bounds u0, v0, u1, v1, with 0 ≤ u0 ≤ u1 ≤ 1 and 0 ≤ v0 ≤ v1 ≤ 1; equal endpoints sample a constant coordinate for a single texel. Full rectangle (0,0,1,1) preserves old behavior. Since ABI 1.13, region commands accept sprite.flags bit 0 (FLIP_X) and bit 1 (FLIP_Y), applied to texture axes before the existing clockwise geometry rotation. Since ABI 1.14 bit 2 (ADDITIVE) enables source-alpha plus destination RGB with separate alpha blending; draw order remains stable. Other bits and all nonzero legacy Forge_DrawSprites flags remain invalid; strides and UV validation are unchanged. Invalid UV is rejected before submit in renderer-enabled builds; disabled backend is UNSUPPORTED.


### Transform3D (ABI 1.16)

| Export | Signature / result |
|---|---|
| Forge_CreateEntity3D | (engine, world, UUID or null, pose or null, out_entity); identity default, output 0 on failure |
| Forge_SetEntityTransform3D | (engine, world, entity, const pose); existing component only |
| Forge_GetEntityTransform3D | (engine, world, entity, out_pose); known 80-byte prefix only, output unchanged on failure |

`ForgeTransform3D` x64 alignment 8, size 80: size offset 0, reserved offset 4 (zero on input), position XYZ 8/16/24, Euler degrees XYZ 32/40/48, scale XYZ 56/64/72. Pos ±100, rotation ±360, scale [0.05,20], finite. World lock; creation/destruction requires Running, pose replacement allowed at a Running/Paused safe point; INVALID_HANDLE for stale/foreign entity, NOT_FOUND for valid entity without the requested component, BUFFER_TOO_SMALL for short struct, INVALID_ARGUMENT for invalid pose. New 3D-only entities may coexist with legacy entities in either World kind, no implicit conversion through the sprite API. Stable component ID 0x4652470000000003, 72-byte little-endian ECS payload. No renderer/physics objects are owned by the component.

### Forge_DrawMeshes3D (ABI 1.15)

`Forge_DrawMeshes3D(engine, const ForgeCamera3D* camera, const ForgeMeshVertex3D* vertices, uint32_t vertex_count, const uint16_t* indices, uint32_t index_count)`. `ForgeCamera3D` is 56 bytes, align 4; uint32 struct_size (at least 56), flags = 0, then eye/target/up XYZ as float, vertical FOV, near and far. `ForgeMeshVertex3D` is 16 bytes, align 4: float XYZ and uint32 RGBA (offset 12; alpha 255). Right-handed Y-up, camera local −Z; finite position bounds ±10⁶, FOV 1–179°, near ≥ 0.001, far > near ≤ 10⁷; nondegenerate camera. Borrowed flattened indexed triangle batch, max 65535 vertices and 196608 UInt16 indices, all indices in range; both counts zero is a no-op, otherwise index count a positive multiple of three. No retained pointers, no partial submission on validation error. Requires active frame on renderer owner thread; wrong state INVALID_STATE, bad structure/count and renderer-enabled invalid geometry INVALID_ARGUMENT, optional absent renderer UNSUPPORTED, failed backend or second nonempty submission BACKEND_ERROR. Opaque depth-tested mesh pass precedes existing 2D screen layer. No model handles, scene/ECS 3D attachment or 3D materials in this contract.

### Digital input (ABI 1.4)

`ForgeDigitalBinding`: uint32_t action_id, uint16_t device, uint16_t control
(stride 8, alignment 4). Device 1 = keyboard (USB HID 1–255), 2 = mouse
(button 1–8). Action IDs are nonzero.

- `Forge_ConfigureDigitalInput(engine, world, const ForgeDigitalBinding* bindings, uint32_t count)`: copy at most 256 bindings / 64 actions; null only for zero count. Map conflicts or invalid controls return INVALID_ARGUMENT; active focus or queued events return INVALID_STATE. Previous map remains on rejection.
- `Forge_QueueInputFocus(engine, world, uint8_t focused)`: queue 0/1 explicit focus.
- `Forge_QueueInputButton(engine, world, uint16_t device, uint16_t control, uint8_t down)`: queue 0/1 transition; invalid parameters return INVALID_ARGUMENT. Either queue function returns RESOURCE_EXHAUSTED on overflow; the next input frame discards the batch and loses focus.
- `Forge_GetDigitalAction(engine, world, uint32_t action_id, uint32_t* out_flags)`: copy flags (held=1, pressed=2, released=4); NOT_FOUND for an unconfigured action. Queries do not consume edge flags.

All functions return ForgeResult, serialize on the owning World mutex, reject stale
World/Engine handles with INVALID_HANDLE, and do not capture OS events. Input is
sampled once before simulation per valid UpdateWorld/StepWorld call, not per
fixed substep. Explicit host focus is necessary after overflow or focus loss.
The window adapter owns delivery of focus events and must not feed editor shortcuts.

### Native Physics 2D (ABI 1.5–1.11, optional)

- `Forge_EnablePhysics2D(engine, world, config)`: only an existing 2D World with exactly 60 Hz fixed step; gravity in m/s², positive scene units per metre. Once per World.
- `Forge_AttachPhysicsBody2D(engine, world, entity, description, boxes, count)`: 1–4096 pre-scaled local oriented boxes in metres; initial pose read from ECS (world units/degrees). One attachment per entity. Motion type, density, friction, restitution, collision layer/mask, gravity scale, damping, sensor and rotation lock.
- `Forge_SetPhysicsVelocity2D` sets linear velocity in m/s; `Forge_ApplyPhysicsImpulse2D` applies a centre-of-mass impulse in N·s to a dynamic body.
- `Forge_GetPhysicsBodyState2D` returns velocity, angular velocity (rad/s), mass (kg). Read position and angle with `Forge_GetEntityTransform2D`.
- `Forge_GetPhysicsContacts2D(engine, world, entity, buffer, capacity, required_count)` (1.6): unique EntityHandles sorted numerically for solid solver contacts from the most recent tick. Includes speculative contacts, excludes sensors and suppressed manifolds; not a geometric overlap query. 4096 raw pair/capacity limit; exceeding the pair budget returns RESOURCE_EXHAUSTED without modifying outputs. Null buffer is allowed only with capacity 0; a nonempty snapshot with insufficient capacity sets required_count, returns BUFFER_TOO_SMALL, and leaves all buffer elements untouched. Empty query succeeds with count zero. Other errors leave both outputs unchanged.
- `Forge_GetPhysicsSensorOverlaps2D(engine, world, sensor, buffer, capacity, required_count)` (1.7): unique non-sensor visitor EntityHandles sorted numerically across the body's sensor shapes, sourced from Box2D's most recent completed step. Respects collision filters; ignores destroyed shapes. Not a generic geometric overlap test or event queue. A body without sensor shapes returns INVALID_ARGUMENT; buffer semantics and total raw 4096 limit match the solid-contact query. OFF returns UNSUPPORTED.
- `Forge_RaycastPhysics2D(engine, world, query, out_hit)` (1.8): nearest surface intersection of a finite segment against current solver geometry (even before the first step or while paused). Query uses world units, zero-based layer 0–7, mask 0–255, reciprocal filters, optional sensor flag and optional live local ignored EntityHandle (zero = none). Shapes initially containing the origin are excluded; equal fractions use stable BodyId then ShapeId. Successful miss sets hit=0 and zero remaining fields, successful hit supplies EntityHandle, world point, outward unit normal, fraction (0,1]. Query/output layouts are 56/48 bytes; caller sets struct_size, only known output prefix is written on success. Invalid world, handle, filter, non-finite/out-of-bounds/degenerate segment, >4096 reported shape candidates, or missing solver never modifies output. OFF preserves the export and returns UNSUPPORTED.
- `Forge_OverlapPhysicsArea2D(engine, world, query, buffer, capacity, required_count)` (1.9): live oriented rectangle overlap via Box2D narrow-phase geometry (including containment and backend touching tolerance). 64-byte query: size, layer/mask/flags, optional live local ignored EntityHandle, center and positive half extents in world units, angle in radians. Filters are reciprocal, sensors opt-in. Unique sorted EntityHandles, maximum 4096 reported shape candidates and output capacity; buffer/count semantics match contact snapshots except an undersized query struct returns BUFFER_TOO_SMALL without changing either output. Works before the first tick and while paused. OFF returns UNSUPPORTED.
- `Forge_CreatePhysicsDistanceJoint2D(engine, world, description, out_joint)` (1.10): create a rigid distance or damped spring with optional connected-body collision. Both entities must own live local solver bodies; at least one dynamic. Input size 72 bytes: size, flags, two EntityHandles, four body-origin-local anchor coordinates and rest length (double world units), hertz and damping (float). 4096 joints/World, no motor or limit. Output opaque handle is unchanged on failure.
- `Forge_GetPhysicsDistanceJoint2D(engine, world, joint, out_state)` (1.10): read current anchor distance and rest length in world units, flags and both live EntityHandles (40-byte struct). No step; caller supplies size. Stale/foreign handles return INVALID_HANDLE, output unchanged.
- `Forge_DestroyPhysicsJoint2D(engine, world, joint)` (1.10): remove the joint without altering its bodies. Body removal/destruction automatically retires all incident handles. OFF builds keep all three exports with UNSUPPORTED.
- `Forge_SetPhysicsAngularVelocity2D(engine, world, entity, radians_per_second)` and `Forge_ApplyPhysicsAngularImpulse2D(engine, world, entity, impulse)` (1.11): unlocked, inertial dynamic bodies only, SI rad/s and kg·m²/s. Finite ±10000 input, impulse resulting angular speed also bounded to ±10000 rad/s; no pose or linear velocity writes. OFF returns UNSUPPORTED.
- `Forge_RemovePhysicsBody2D` detaches the body while preserving the current ECS pose. Destroying the entity or World also releases bodies. While attached, direct Transform2D writes are rejected (detach first). Body shapes and scale are immutable in this increment.
- Solver follows every actual fixed tick, including paused F6; poses are published before PhysicsSync. Native failures and out-of-bounds poses stop the update with a diagnostic; no rollback of the solver tick is promised.
- ABI structs: config 16 bytes, body description 36, fixed-stride box 44, state 20. Config/description/state use struct_size; output writes only known prefix. Existing ABI layouts unchanged. When built without FORGE_ENABLE_BOX2D the functions return FORGE_UNSUPPORTED.

### Physics3D (ABI 1.17)

| Function | Contract |
|---|---|
| Forge_EnablePhysics3D | 16-byte config; enable 60 Hz 3D World (Jolt ON). |
| Forge_AttachPhysicsBody3D | 60-byte description; existing Transform3D entity, box/sphere, static/dynamic, SI. |
| Forge_DetachPhysicsBody3D | Remove body; retain ECS entity and pose. |
| Forge_GetPhysicsBody3DState | 60-byte state: position, normalized XYZW, linear/angular velocity. No output write on failure. |
| Forge_SetPhysicsBody3DVelocity | Dynamic body only, world-space m/s. |
| Forge_ApplyPhysicsBody3DImpulse | Dynamic body only, world-space kg·m/s at center of mass. |

Reserved fields must be zero; undersized structures fail with BUFFER_TOO_SMALL. Duplicate binding is CONFLICT; stale/foreign entity is INVALID_HANDLE. The default OFF build retains all exports as UNSUPPORTED.

### Physics3D motion (ABI 1.18)

| Function | Contract |
|---|---|
| Forge_AttachPhysicsBody3DWithMotion | Atomic extended attach; 24-byte motion description, unchanged base description. |
| Forge_SetPhysicsBody3DAngularVelocity | Dynamic body only, world-space rad/s. |
| Forge_ApplyPhysicsBody3DAngularImpulse | Dynamic body only, world-space kg·m²/s. |

### Physics3D query (ABI 1.19)

| Function | Contract |
|---|---|
| Forge_QueryPhysics3DSegment | Read-only nearest finite segment contact: mask, optional ignored owned entity, caller-owned 48-byte result. |

### Physics3D sphere overlap (ABI 1.20)

| Function | Contract |
|---|---|
| Forge_OverlapPhysicsSphere3D | Read-only spherical narrow-phase overlap, 32-byte query, static/dynamic mask, ignore entity, sorted unique entity handles (max 256). Count-only discovery, no partial buffer writes. |

### Physics3D last-step contacts (ABI 1.21)

| Function | Contract |
|---|---|
| `Forge_GetPhysicsBody3DLastStepContacts` | Live 3D body → sorted unique counterpart handles from last completed solve, max 256. Empty success; undersized capacity returns count only. Sleeping/inactive pairs may be absent, not a persistent collision event. Jolt OFF: `FORGE_UNSUPPORTED`. |

### Physics3D cylinder (ABI 1.22)

Existing `Forge_AttachPhysicsBody3D` and `Forge_AttachPhysicsBody3DWithMotion` accept `FORGE_PHYSICS3D_CYLINDER` (3). No new symbols or struct layouts. Local Y half-height and XZ radius define the true solver shape.

### Physics3D capsule (ABI 1.23)

Existing `Forge_AttachPhysicsBody3D` and `Forge_AttachPhysicsBody3DWithMotion` accept `FORGE_PHYSICS3D_CAPSULE` (4). Local Y half-length between cap centres and radius define the true solver capsule; total height is twice their sum. No new symbols or struct layouts.

### Physics3D rotation locks (ABI 1.24)

`Forge_AttachPhysicsBody3DConstrained` adds explicit rotation-lock mask 0–7 to the existing body and motion descriptors. Bits `FORGE_PHYSICS3D_LOCK_ROTATION_X`, `_Y`, `_Z` constrain world angular axes in Jolt; translation remains unconstrained. Requires ABI 1.24; existing entrypoints do not lock axes.

### Physics3D ground support (ABI 1.25)

`Forge_QueryPhysics3DGround(engine, world, query, out_hit)` — read-only closest qualifying support beneath a live attached body, casting its real shape in world −Y, excluding itself. Distance .005–2 m; min normal Y .05–1; static/dynamic mask 1/2/3. Hit includes counterpart handle, cast fraction, point and unit normal. Successful miss = zero handle/point/normal, fraction 1. Errors preserve output, OFF = UNSUPPORTED.

### Physics3D persistent contacts (ABI 1.26)

| Function | Contract |
|---|---|
| `Forge_GetPhysicsBody3DContacts` | Read Active (0), Began (1) or Ended (2), latest successful fixed tick; sorted unique live handles; sleep retention, immediate destruction purge; max 256 capacity; Jolt OFF UNSUPPORTED. Does not replace ABI 1.21. |


### Physics3D collision filters (ABI 1.27)

| Function | Contract |
|---|---|
| Forge_AttachPhysicsBody3DFiltered | Atomic body/motion/rotation-lock attach, with 16-byte filter descriptor; layer 0–7, mask 0–255, reserved 0. Old attach defaults 0/255; Jolt OFF unsupported. |

### Physics3D static sensors (ABI 1.28)

| Symbol | Contract |
|---|---|
| Forge_AttachPhysicsSensor3D | Atomically attach a static, non-solid sensor volume using existing body and filter descriptors. Invalid shape, motion, mask, reserved or size fails without publication; Jolt OFF unsupported. |
| Forge_GetPhysicsBody3DSensorContacts | Separate Active/Began/Ended sensor pairs for either participant. Sorted live handles; same capacity and non-consuming rules as existing solid contact query. Jolt OFF unsupported. |

### Physics3D distance joints (ABI 1.29)

| Symbol | Contract |
|---|---|
| Forge_CreatePhysicsDistanceJoint3D | Create a fixed-distance or damped spring constraint between two live attached solid entities in the same 3D world. 64-byte description, local COM anchors and SI values. On failure the output handle is unchanged; 512 joint limit. |
| Forge_DestroyPhysicsJoint3D | Release a live world-owned opaque 3D joint. Does not remove either attached body. Stale/foreign handles fail. |
| Forge_GetPhysicsDistanceJoint3D | Read actual world-space anchors, current length and both live entity handles into 64-byte state, without advancing. Output untouched on failure. |

All three are exported with Jolt OFF and return FORGE_UNSUPPORTED without reading or writing caller buffers. Existing ABI layouts and joint2D functions unchanged.

### Batched 2D presentation read (ABI 1.30)
- `Forge_GetSnapshot2D(engine, world, entities, count, output, capacity)`: caller-owned arrays, count 1–128, capacity in output records. Input and output must not overlap. The live world is locked once per batch; rows preserve caller order (duplicate handles allowed).
- `ForgeSnapshot2D` x64: 568 bytes: existing 48-byte Transform2D (including struct size), uint32 path length, uint32 zero reserved, 512-byte UTF-8 path. Missing Sprite2D is length 0, not a read error. The path is not null-terminated; unused bytes unspecified. No live handles or pointers escape.
- All rows remain unchanged on failure: invalid engine/world/entity, stale/foreign entity, 3D-only entity, invalid count or insufficient capacity. The binding is independent of renderer/physics options. Single-row APIs remain unchanged.
- Editor F5/standalone reuse one bounded row buffer per world; if the export is paired with an older library missing the new entry point, it permanently falls back to single-row calls. Live transforms and animation paths are still read each capture; unchanged immutable frame identities are preserved.
