#pragma once

#include <stdint.h>

#if defined(_WIN32)
    #define FORGE_CALL __cdecl
    #if defined(FORGE_BUILDING_ENGINE)
        #define FORGE_API __declspec(dllexport)
    #elif defined(FORGE_STATIC)
        #define FORGE_API
    #else
        #define FORGE_API __declspec(dllimport)
    #endif
#else
    #define FORGE_API __attribute__((visibility("default")))
    #define FORGE_CALL
#endif

#ifdef __cplusplus
extern "C" {
#endif

/// @brief Fixed-width result code shared by native and managed callers.
typedef uint32_t ForgeResult;
typedef uint64_t ForgeEngineHandle;
typedef uint64_t ForgeWorldHandle;
typedef uint64_t ForgeEntityHandle;
typedef uint64_t ForgeOperationId;
typedef uint64_t ForgeComponentTypeId;
typedef uint64_t ForgeBufferToken;
typedef uint64_t ForgeTextureHandle;

#define FORGE_OK                       ((ForgeResult)0)
#define FORGE_INVALID_ARGUMENT         ((ForgeResult)1)
#define FORGE_INVALID_STATE            ((ForgeResult)2)
#define FORGE_UNSUPPORTED_VERSION      ((ForgeResult)3)
#define FORGE_INVALID_HANDLE           ((ForgeResult)4)
#define FORGE_NOT_FOUND                ((ForgeResult)5)
#define FORGE_BUFFER_TOO_SMALL         ((ForgeResult)6)
#define FORGE_PERMISSION_DENIED        ((ForgeResult)7)
#define FORGE_TIMEOUT                  ((ForgeResult)8)
#define FORGE_CANCELLED                ((ForgeResult)9)
#define FORGE_OUT_OF_MEMORY            ((ForgeResult)10)
#define FORGE_IO_ERROR                 ((ForgeResult)11)
#define FORGE_BACKEND_ERROR            ((ForgeResult)12)
#define FORGE_RESOURCE_EXHAUSTED       ((ForgeResult)13)
#define FORGE_CONFLICT                 ((ForgeResult)14)
#define FORGE_INTERNAL_ERROR           ((ForgeResult)15)
#define FORGE_UNSUPPORTED              ((ForgeResult)16)

#define FORGE_ENGINE_STATE_INITIALIZING ((uint32_t)1)
#define FORGE_ENGINE_STATE_READY        ((uint32_t)2)
#define FORGE_ENGINE_STATE_SHUTTING_DOWN ((uint32_t)3)
#define FORGE_ENGINE_STATE_SHUTDOWN     ((uint32_t)4)
#define FORGE_ENGINE_STATE_FAILED       ((uint32_t)5)

#define FORGE_WORLD_KIND_2D              ((uint32_t)1)
#define FORGE_WORLD_KIND_3D              ((uint32_t)2)

#define FORGE_RENDER_SURFACE_VSYNC        ((uint32_t)1)

#define FORGE_COMPONENT_TYPE_TRANSFORM2D ((uint64_t)0x4652470000000001ULL)
#define FORGE_COMPONENT_TYPE_SPRITE2D    ((uint64_t)0x4652470000000002ULL)
#define FORGE_COMPONENT_TYPE_TRANSFORM3D ((uint64_t)0x4652470000000003ULL)

#define FORGE_OPERATION_QUEUED          ((uint32_t)1)
#define FORGE_OPERATION_RUNNING         ((uint32_t)2)
#define FORGE_OPERATION_SUCCEEDED       ((uint32_t)3)
#define FORGE_OPERATION_FAILED          ((uint32_t)4)
#define FORGE_OPERATION_CANCELLED       ((uint32_t)5)

/// @brief RFC 9562 UUID bytes in network byte order.
typedef struct ForgeUuid
{
    uint8_t bytes[16];
} ForgeUuid;

/// @brief ABI and engine version returned by the native host.
typedef struct ForgeApiVersion
{
    uint32_t struct_size;
    uint32_t abi_major;
    uint32_t abi_minor;
    uint32_t engine_major;
    uint32_t engine_minor;
    uint32_t engine_patch;
} ForgeApiVersion;

/// @brief Borrowed initialization paths; native code copies values it retains.
typedef struct ForgeHostConfig
{
    uint32_t struct_size;
    uint32_t flags;
    const char* project_root_utf8;
    uint32_t project_root_length;
    const char* diagnostics_path_utf8;
    uint32_t diagnostics_path_length;
} ForgeHostConfig;

/// @brief World configuration with explicit fixed-step and time-scale values.
typedef struct ForgeWorldConfig
{
    uint32_t struct_size;
    uint32_t world_kind;
    double fixed_delta_seconds;
    uint32_t max_substeps;
    double time_scale;
    uint32_t flags;
} ForgeWorldConfig;

/// @brief Native window surface used to initialize the optional graphics backend.
typedef struct ForgeRenderSurface
{
    uint32_t struct_size;
    uint32_t flags;
    void* native_display_handle;
    void* native_window_handle;
    uint32_t width;
    uint32_t height;
    uint32_t clear_color_rgba;
} ForgeRenderSurface;

/// @brief Versioned descriptor for a tightly packed RGBA8 texture upload.
typedef struct ForgeTexture2DDesc
{
    uint32_t struct_size;
    uint32_t width;
    uint32_t height;
    uint32_t format;
    uint32_t flags;
} ForgeTexture2DDesc;

#define FORGE_TEXTURE_FORMAT_RGBA8 ((uint32_t)1)

/// @brief Fixed-width transform data stored by the native ECS runtime.
typedef struct ForgeTransform2D
{
    uint32_t struct_size;
    double position_x;
    double position_y;
    double rotation_degrees;
    double scale_x;
    double scale_y;
} ForgeTransform2D;

/// @brief ABI 1.30: bounded read-only 2D presentation snapshot; zero path length means no Sprite2D.
/// Exactly path_length bytes are written, with no terminator. Unused path bytes are unspecified.
#define FORGE_SNAPSHOT2D_MAX_BATCH ((uint32_t)128)
#define FORGE_SNAPSHOT2D_PATH_CAPACITY ((uint32_t)512)
typedef struct ForgeSnapshot2D
{
    ForgeTransform2D transform;
    uint32_t path_length;
    uint32_t reserved;
    uint8_t path_utf8[FORGE_SNAPSHOT2D_PATH_CAPACITY];
} ForgeSnapshot2D;

/// @brief ABI 1.16 scene-local 3D pose, Y-up, scale then X/Y/Z Euler degrees then translation.
/// Coordinates ±100, angles ±360, scale [0.05,20]. Reserved must be zero on input.
typedef struct ForgeTransform3D
{
    uint32_t struct_size;
    uint32_t reserved;
    double position_x, position_y, position_z;
    double rotation_x_degrees, rotation_y_degrees, rotation_z_degrees;
    double scale_x, scale_y, scale_z;
} ForgeTransform3D;

/// @brief Fixed-step result returned by a world update.
typedef struct ForgeUpdateResult
{
    uint32_t struct_size;
    uint32_t steps_executed;
    uint8_t backlog_clamped;
    uint8_t reserved[3];
    double interpolation_alpha;
} ForgeUpdateResult;

/// @brief Query result for an asynchronous native operation.
typedef struct ForgeOperationInfo
{
    uint32_t struct_size;
    uint32_t state;
    ForgeResult result;
    uint8_t cancellable;
    uint8_t reserved[3];
    float progress;
    ForgeUuid diagnostic_id;
} ForgeOperationInfo;

/// @brief Borrowed output bytes with an explicit Forge-owned release token.
typedef struct ForgeBuffer
{
    uint32_t struct_size;
    const uint8_t* data;
    uint64_t size;
    ForgeBufferToken buffer_token;
} ForgeBuffer;

/// @brief Returns the ABI and engine version; this query is independent of Engine initialization.
FORGE_API ForgeResult FORGE_CALL Forge_GetApiVersion(ForgeApiVersion* out_version);

/// @brief Copies the calling thread's last error text into a caller-owned UTF-8 buffer.
FORGE_API ForgeResult FORGE_CALL Forge_GetLastError(
    char* buffer_utf8,
    uint64_t capacity_bytes,
    uint64_t* out_required_bytes);

/// @brief Returns the diagnostic UUID associated with the calling thread's last error.
FORGE_API ForgeResult FORGE_CALL Forge_GetDiagnosticId(ForgeUuid* out_diagnostic_id);

/// @brief Initializes one Engine session from a versioned host configuration.
FORGE_API ForgeResult FORGE_CALL Forge_Initialize(
    const ForgeHostConfig* config,
    ForgeEngineHandle* out_engine);

/// @brief Shuts down the Engine session and invalidates its owned handles and buffers.
FORGE_API ForgeResult FORGE_CALL Forge_Shutdown(ForgeEngineHandle engine);

/// @brief Returns the current Engine lifecycle state.
FORGE_API ForgeResult FORGE_CALL Forge_GetEngineState(
    ForgeEngineHandle engine,
    uint32_t* out_state);

/// @brief Creates a 2D or 3D simulation world using a versioned world configuration.
FORGE_API ForgeResult FORGE_CALL Forge_CreateWorld(
    ForgeEngineHandle engine,
    const ForgeWorldConfig* config,
    ForgeWorldHandle* out_world);

/// @brief Destroys a world and invalidates all entity handles owned by it.
FORGE_API ForgeResult FORGE_CALL Forge_DestroyWorld(
    ForgeEngineHandle engine,
    ForgeWorldHandle world);

/// @brief Advances a world by bounded fixed steps and reports interpolation state.
FORGE_API ForgeResult FORGE_CALL Forge_UpdateWorld(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    double frame_delta_seconds,
    ForgeUpdateResult* out_result);

/// @brief Replaces an entity's native forge.transform2d component at a World safe point.
FORGE_API ForgeResult FORGE_CALL Forge_SetEntityTransform2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgeTransform2D* transform);

/// @brief Reads an entity's native forge.transform2d component.
FORGE_API ForgeResult FORGE_CALL Forge_GetEntityTransform2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeTransform2D* out_transform);

/// @brief Reads 1–128 live 2D entities in caller order under one World lock.
/// Output must not overlap input and capacity is in records. Every output remains unchanged on failure.
FORGE_API ForgeResult FORGE_CALL Forge_GetSnapshot2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgeEntityHandle* entities,
    uint32_t count, ForgeSnapshot2D* output, uint32_t capacity);

/// @brief Creates a 3D-only entity in either World kind, without adding Transform2D.
/// Running World only. Null UUID generates one; null transform uses identity. Both are borrowed for this call.
FORGE_API ForgeResult FORGE_CALL Forge_CreateEntity3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgeUuid* entity_uuid_or_null,
    const ForgeTransform3D* transform_or_null, ForgeEntityHandle* out_entity);

/// @brief Replaces an existing forge.transform3d component at a World safe point.
FORGE_API ForgeResult FORGE_CALL Forge_SetEntityTransform3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgeTransform3D* transform);

/// @brief Copies the existing 3D pose; output remains unchanged on failure.
FORGE_API ForgeResult FORGE_CALL Forge_GetEntityTransform3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeTransform3D* out_transform);

/// @brief ABI 1.17 optional native 3D physics, metre/kg/second, Y up. Box extents are pre-scaled.
/// The solver owns the attached entity's position and rotation; the render scale remains unchanged.
/// Only static and dynamic bodies are supported. Calls return FORGE_UNSUPPORTED without Jolt.
#define FORGE_PHYSICS3D_BOX    ((uint32_t)1)
#define FORGE_PHYSICS3D_SPHERE ((uint32_t)2)
/// ABI 1.22: Y-axis cylinder, half_y and radius only.
#define FORGE_PHYSICS3D_CYLINDER ((uint32_t)3)
/// ABI 1.23: Y-axis capsule, half_y between cap centres and radius only.
#define FORGE_PHYSICS3D_CAPSULE ((uint32_t)4)

typedef struct ForgePhysics3DConfig {
    uint32_t struct_size;
    float gravity_x, gravity_y, gravity_z;
} ForgePhysics3DConfig;

typedef struct ForgePhysics3DBodyDesc {
    uint32_t struct_size, motion, shape, reserved;
    float half_x, half_y, half_z, radius;
    float velocity_x, velocity_y, velocity_z;
    float density, friction, restitution, gravity_factor;
} ForgePhysics3DBodyDesc;

typedef struct ForgePhysics3DBodyState {
    uint32_t struct_size, motion;
    float position_x, position_y, position_z;
    float rotation_x, rotation_y, rotation_z, rotation_w; /* normalized XYZW */
    float velocity_x, velocity_y, velocity_z;
    float angular_velocity_x, angular_velocity_y, angular_velocity_z; /* radians/s */
} ForgePhysics3DBodyState;

/// @brief Enables a 60 Hz solver in a 3D World; no implicit bodies are created.
FORGE_API ForgeResult FORGE_CALL Forge_EnablePhysics3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics3DConfig* config);
/// @brief Attaches one explicit box/sphere/cylinder/capsule to a Transform3D entity in the enabled World.
FORGE_API ForgeResult FORGE_CALL Forge_AttachPhysicsBody3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description);
/// @brief Removes a body, preserving the entity and its last ECS pose.
FORGE_API ForgeResult FORGE_CALL Forge_DetachPhysicsBody3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity);
/// @brief Reads the authoritative body state. Output remains unchanged on failure.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsBody3DState(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgePhysics3DBodyState* out_state);
/// @brief Replaces a dynamic body's world-space linear velocity.
FORGE_API ForgeResult FORGE_CALL Forge_SetPhysicsBody3DVelocity(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y, float z);
/// @brief Adds a world-space linear impulse at a dynamic body's center of mass.
FORGE_API ForgeResult FORGE_CALL Forge_ApplyPhysicsBody3DImpulse(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y, float z);

/// @brief ABI 1.18 additive initial rotation/damping extension, seconds and radians.
typedef struct ForgePhysics3DMotionDesc {
    uint32_t struct_size;
    float angular_velocity_x, angular_velocity_y, angular_velocity_z;
    float linear_damping, angular_damping;
} ForgePhysics3DMotionDesc;
/// @brief Attaches a body atomically with explicit initial angular velocity and damping.
FORGE_API ForgeResult FORGE_CALL Forge_AttachPhysicsBody3DWithMotion(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion);
/// ABI 1.24: lock world-space rotation axes when attaching a dynamic body.
#define FORGE_PHYSICS3D_LOCK_ROTATION_X ((uint32_t)1)
#define FORGE_PHYSICS3D_LOCK_ROTATION_Y ((uint32_t)2)
#define FORGE_PHYSICS3D_LOCK_ROTATION_Z ((uint32_t)4)
/// @brief Atomically attach with initial motion and a rotation-lock bitmask (0..7).
/// All translations remain free; static bodies require zero mask, locked initial angular components must be zero.
FORGE_API ForgeResult FORGE_CALL Forge_AttachPhysicsBody3DConstrained(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion, uint32_t rotation_locks);
/// ABI 1.27 additive collision categories (0..7) and mutual mask (0..255).
typedef struct ForgePhysics3DFilterDesc {
    uint32_t struct_size, collision_layer, collision_mask, reserved;
} ForgePhysics3DFilterDesc;
/// @brief Atomically attach with initial motion, rotation locks and explicit collision filtering.
/// Both masks must accept the other's category; mask zero means no physical contacts.
/// Existing attach APIs use category 0/mask 255; spatial inspection remains motion-mask based.
FORGE_API ForgeResult FORGE_CALL Forge_AttachPhysicsBody3DFiltered(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DMotionDesc* motion, uint32_t rotation_locks,
    const ForgePhysics3DFilterDesc* filter);
/// ABI 1.28: attach a static non-solid sensor volume atomically with an explicit category/mask.
/// Description must be static; no initial motion or rotation locks. Existing attach APIs remain solid.
FORGE_API ForgeResult FORGE_CALL Forge_AttachPhysicsSensor3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics3DBodyDesc* description, const ForgePhysics3DFilterDesc* filter);
/// @brief Replaces a dynamic body's world-space angular velocity (radians/s).
FORGE_API ForgeResult FORGE_CALL Forge_SetPhysicsBody3DAngularVelocity(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y, float z);
/// @brief Adds a dynamic body's world-space angular impulse (kg*m^2/s).
FORGE_API ForgeResult FORGE_CALL Forge_ApplyPhysicsBody3DAngularImpulse(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y, float z);

/// @brief ABI 1.19 read-only 3D segment query. World metres; mask 1 static, 2 dynamic.
typedef struct ForgePhysics3DSegmentQuery {
    uint32_t struct_size, mask;
    ForgeEntityHandle ignore_entity; /* 0 or an attached entity in the same World */
    float start_x, start_y, start_z, end_x, end_y, end_z;
} ForgePhysics3DSegmentQuery;
typedef struct ForgePhysics3DSegmentHit {
    uint32_t struct_size, hit;
    ForgeEntityHandle entity;
    float fraction, point_x, point_y, point_z, normal_x, normal_y, normal_z;
    uint32_t reserved;
} ForgePhysics3DSegmentHit;
/// @brief Finds nearest exact solver intersection; no hit is success with entity=0, fraction=1, point=end.
FORGE_API ForgeResult FORGE_CALL Forge_QueryPhysics3DSegment(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    const ForgePhysics3DSegmentQuery* query, ForgePhysics3DSegmentHit* out_hit);

/// @brief ABI 1.25 downward sweep of the actual attached collider, excluding itself.
typedef struct ForgePhysics3DGroundQuery {
    uint32_t struct_size, mask;
    ForgeEntityHandle source_entity;
    float distance, min_normal_y;
} ForgePhysics3DGroundQuery;
typedef struct ForgePhysics3DGroundHit {
    uint32_t struct_size, hit;
    ForgeEntityHandle entity;
    float fraction, point_x, point_y, point_z, normal_x, normal_y, normal_z;
    uint32_t reserved;
} ForgePhysics3DGroundHit;
/// @brief Read-only nearest upward-facing support, distance .005–2m, min_normal_y .05–1.
/// A completed miss returns hit/entity=0, fraction=1, zero point and normal. No failure writes output.
FORGE_API ForgeResult FORGE_CALL Forge_QueryPhysics3DGround(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    const ForgePhysics3DGroundQuery* query, ForgePhysics3DGroundHit* out_hit);

/// @brief ABI 1.20 spherical overlap query, metres; mask 1 static, 2 dynamic.
typedef struct ForgePhysics3DSphereQuery {
    uint32_t struct_size, mask;
    ForgeEntityHandle ignore_entity; /* 0 or an attached entity in the same World */
    float center_x, center_y, center_z, radius;
} ForgePhysics3DSphereQuery;
/// @brief Read-only sorted unique live entity handles (max 256); miss is successful count=0.
/// If capacity is insufficient, only required_count is written. Other failures write neither output.
/// A null buffer is allowed only with capacity=0.
FORGE_API ForgeResult FORGE_CALL Forge_OverlapPhysicsSphere3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics3DSphereQuery* query,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// @brief ABI 1.21 last completed Jolt solve contacts for one attached live body.
/// Sorted unique live counterpart handles; excludes self, destroyed and unrelated bodies.
/// Inactive pairs may be absent; not persistent geometric overlap or enter/exit events.
/// Before the first step or for an empty snapshot, success with count=0.
/// Insufficient capacity only writes required_count; other failures leave outputs untouched.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsBody3DLastStepContacts(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// @brief ABI 1.26 persistent solver contacts and transitions of the last successful fixed step.
/// 0 active, 1 began, 2 ended. Inactive body pairs keep their last confirmed contact until wake.
/// Destruction/detach invalidates pairs immediately, with no dangling counterpart events.
/// Repeated queries do not consume transitions; no steps or failures modify caller output except
/// insufficient capacity, which writes only required_count. Before the first step, all sets are empty.
typedef enum ForgePhysics3DContactSet {
    FORGE_CONTACT3D_ACTIVE = 0,
    FORGE_CONTACT3D_BEGAN = 1,
    FORGE_CONTACT3D_ENDED = 2
} ForgePhysics3DContactSet;
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsBody3DContacts(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, uint32_t contact_set,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// ABI 1.28: non-solid sensor pairs using the same Active/Began/Ended and capacity contract.
/// Either attached participant is a valid source. Solid contacts and spatial queries exclude sensors.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsBody3DSensorContacts(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, uint32_t contact_set,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// ABI 1.29: a world-owned 3D distance joint; opaque handle distinct from Physics2D.
typedef uint64_t ForgePhysics3DJointHandle;
typedef struct ForgePhysics3DDistanceJointDesc {
    uint32_t struct_size, reserved;
    ForgeEntityHandle first_entity, second_entity;
    float anchor_first_x, anchor_first_y, anchor_first_z;
    float anchor_second_x, anchor_second_y, anchor_second_z;
    float rest_length, hertz, damping_ratio;
    uint32_t reserved2;
} ForgePhysics3DDistanceJointDesc;
typedef struct ForgePhysics3DDistanceJointState {
    uint32_t struct_size, reserved;
    ForgeEntityHandle first_entity, second_entity;
    float world_anchor_first_x, world_anchor_first_y, world_anchor_first_z;
    float world_anchor_second_x, world_anchor_second_y, world_anchor_second_z;
    float rest_length, current_length, hertz, damping_ratio;
} ForgePhysics3DDistanceJointState;
/// Local COM anchors in metres; rigid if hertz=damping_ratio=0, otherwise a damped spring.
/// Both live attached solid endpoints must belong to this 3D World; at least one dynamic.
/// The pair retains its physical filters. Output is written only on successful creation.
FORGE_API ForgeResult FORGE_CALL Forge_CreatePhysicsDistanceJoint3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics3DDistanceJointDesc* description,
    ForgePhysics3DJointHandle* out_joint);
/// Release one live joint; endpoint detachment/destruction automatically releases its joints.
FORGE_API ForgeResult FORGE_CALL Forge_DestroyPhysicsJoint3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgePhysics3DJointHandle joint);
/// Read current world anchors/length without advancing the simulation. No failure writes the output.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsDistanceJoint3D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgePhysics3DJointHandle joint,
    ForgePhysics3DDistanceJointState* out_state);

/// @brief Adds or replaces an entity's project-relative forge.sprite2d asset reference.
FORGE_API ForgeResult FORGE_CALL Forge_SetEntitySprite2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const char* asset_path_utf8, uint32_t asset_path_length);

/// @brief Copies an entity's sprite asset path; required_bytes receives its UTF-8 byte length.
FORGE_API ForgeResult FORGE_CALL Forge_GetEntitySprite2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    char* buffer, uint32_t capacity, uint32_t* required_bytes);

/// @brief ABI 1.5 optional native physics. Shape geometry, velocities and impulses use SI units.
/// Initial pose is taken from the ECS Transform2D (world units/degrees).
#define FORGE_PHYSICS_STATIC    ((uint32_t)1)
#define FORGE_PHYSICS_KINEMATIC ((uint32_t)2)
#define FORGE_PHYSICS_DYNAMIC   ((uint32_t)3)
#define FORGE_PHYSICS_FIXED_ROTATION ((uint32_t)1)
#define FORGE_PHYSICS_SENSOR         ((uint32_t)1)
#define FORGE_PHYSICS_ONE_WAY        ((uint32_t)2)

typedef struct ForgePhysics2DConfig
{
    uint32_t struct_size;
    float gravity_x;
    float gravity_y;
    float units_per_metre;
} ForgePhysics2DConfig;

typedef struct ForgePhysics2DBodyDesc
{
    uint32_t struct_size;
    uint32_t motion;
    uint32_t flags;
    float velocity_x;
    float velocity_y;
    float angular_velocity;
    float gravity_scale;
    float linear_damping;
    float angular_damping;
} ForgePhysics2DBodyDesc;

/// @brief Fixed-stride shape array elements. Centers/extents are pre-scaled local metres.
typedef struct ForgePhysics2DBox
{
    float center_x;
    float center_y;
    float half_width;
    float half_height;
    float angle_radians;
    float density;
    float friction;
    float restitution;
    uint32_t layer;
    uint32_t mask;
    uint32_t flags;
} ForgePhysics2DBox;

typedef struct ForgePhysics2DBodyState
{
    uint32_t struct_size;
    float velocity_x;
    float velocity_y;
    float angular_velocity;
    float mass;
} ForgePhysics2DBodyState;

/// @brief Enable once per 2D world, with fixed delta exactly 1/60 s. OFF builds return UNSUPPORTED.
FORGE_API ForgeResult FORGE_CALL Forge_EnablePhysics2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DConfig* config);
/// @brief Add a body to an entity with 1..4096 boxes; duplicate attachment is rejected.
FORGE_API ForgeResult FORGE_CALL Forge_AttachPhysicsBody2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    const ForgePhysics2DBodyDesc* description, const ForgePhysics2DBox* boxes, uint32_t count);
/// @brief Remove a body while preserving its last ECS pose.
FORGE_API ForgeResult FORGE_CALL Forge_RemovePhysicsBody2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity);
/// @brief Temporarily bypass one-way supports for this dynamic body only.
FORGE_API ForgeResult FORGE_CALL Forge_DropThrough2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity);
/// @brief Apply a center-of-mass impulse to a dynamic body.
FORGE_API ForgeResult FORGE_CALL Forge_ApplyPhysicsImpulse2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y);
/// @brief Set linear velocity of a dynamic or kinematic body in metres per second.
FORGE_API ForgeResult FORGE_CALL Forge_SetPhysicsVelocity2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float x, float y);
/// @brief ABI 1.11: set angular velocity in radians/s on a dynamic body with unlocked rotation.
FORGE_API ForgeResult FORGE_CALL Forge_SetPhysicsAngularVelocity2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float radians_per_second);
/// @brief ABI 1.11: apply an angular impulse in kg*m^2/s to a dynamic body with unlocked rotation.
/// @details Both angular commands reject nonfinite/over-limit values and non-inertial bodies.
/// The impulse also rejects resulting speed beyond 10000 rad/s. OFF builds return UNSUPPORTED.
FORGE_API ForgeResult FORGE_CALL Forge_ApplyPhysicsAngularImpulse2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, float impulse);
/// @brief Read physics state; position and rotation are in the ECS Transform2D.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsBodyState2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity, ForgePhysics2DBodyState* out_state);

/// @brief ABI 1.6: copy unique, sorted EntityHandles for solid solver contacts (including speculative pairs).
/// @details NULL/0 is a size query; capacity is capped at 4096. BUFFER_TOO_SMALL sets
/// required_count and leaves the buffer untouched. Other errors leave both outputs untouched.
/// Sensors are excluded; a snapshot reflects the latest completed solver step, not an overlap test.
/// OFF builds return UNSUPPORTED.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsContacts2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle entity,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// @brief ABI 1.7: copy unique, sorted EntityHandles overlapping a sensor body's sensor shapes.
/// @details Same bounded/no-partial-write buffer contract as Forge_GetPhysicsContacts2D.
/// Uses the latest solver step, filters out sensor visitors and destroyed shapes; a non-sensor body
/// returns INVALID_ARGUMENT. OFF builds return UNSUPPORTED.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsSensorOverlaps2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgeEntityHandle sensor,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// @brief Include sensor shapes in an otherwise solid-only geometric ray query.
#define FORGE_PHYSICS_RAY_INCLUDE_SENSORS ((uint32_t)1)

/// @brief ABI 1.8: line segment in scene world units. Layer is 0..7, mask is 0..255.
/// @details ignore_entity is zero or an alive entity in the same World. Shape masks also filter this layer.
typedef struct ForgePhysics2DRay
{
    uint32_t struct_size;
    uint32_t layer;
    uint32_t mask;
    uint32_t flags;
    ForgeEntityHandle ignore_entity;
    double start_x;
    double start_y;
    double end_x;
    double end_y;
} ForgePhysics2DRay;

/// @brief ABI 1.8: closest hit in scene world units, unit normal, fraction in (0,1].
/// @details A successful miss has hit=0 and zero other fields (except struct_size).
typedef struct ForgePhysics2DRayHit
{
    uint32_t struct_size;
    uint32_t hit;
    ForgeEntityHandle entity;
    double position_x;
    double position_y;
    float normal_x;
    float normal_y;
    float fraction;
    uint32_t reserved;
} ForgePhysics2DRayHit;

/// @brief Geometric raycast (not a solver contact or initial-overlap test).
/// @details Errors leave output untouched. The output's struct_size is supplied by the caller.
/// OFF builds return UNSUPPORTED. Does not advance or modify the world.
FORGE_API ForgeResult FORGE_CALL Forge_RaycastPhysics2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DRay* query,
    ForgePhysics2DRayHit* out_hit);

/// @brief Include sensors in an otherwise solid-only oriented rectangle query.
#define FORGE_PHYSICS_AREA_INCLUDE_SENSORS ((uint32_t)1)

/// @brief ABI 1.9: oriented rectangle (center/half extents in world units, angle in radians).
/// @details Layer 0..7, mask 0..255; shape filters are reciprocal. Ignore zero or a live local entity.
typedef struct ForgePhysics2DArea
{
    uint32_t struct_size;
    uint32_t layer;
    uint32_t mask;
    uint32_t flags;
    ForgeEntityHandle ignore_entity;
    double center_x;
    double center_y;
    double half_extent_x;
    double half_extent_y;
    double angle;
} ForgePhysics2DArea;

/// @brief Read unique sorted EntityHandles intersecting the rectangle's live Box2D geometry.
/// @details Capacity <=4096, NULL buffer only with capacity=0. BUFFER_TOO_SMALL writes required_count
/// only; other errors change neither output. Success writes count and exactly count handles.
/// OFF builds return UNSUPPORTED. Does not advance or modify the world.
FORGE_API ForgeResult FORGE_CALL Forge_OverlapPhysicsArea2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DArea* query,
    ForgeEntityHandle* buffer, uint32_t capacity, uint32_t* required_count);

/// @brief ABI 1.10: distance joint handle; zero is invalid, tied to the creating World.
typedef uint64_t ForgePhysicsJointHandle;
#define FORGE_PHYSICS_JOINT_SPRING ((uint32_t)1)
#define FORGE_PHYSICS_JOINT_COLLIDE_CONNECTED ((uint32_t)2)

/// @brief Distance constraint between two live attached bodies. Anchors are local world units,
/// relative to body origins (already scaled by the caller if desired); rest length is world units.
/// Spring hertz is 0.1..30 when enabled (0..30 otherwise), damping ratio 0..1.
typedef struct ForgePhysics2DDistanceJoint
{
    uint32_t struct_size;
    uint32_t flags;
    ForgeEntityHandle first_entity;
    ForgeEntityHandle second_entity;
    double anchor_first_x;
    double anchor_first_y;
    double anchor_second_x;
    double anchor_second_y;
    double rest_length;
    float hertz;
    float damping_ratio;
} ForgePhysics2DDistanceJoint;

/// @brief Live joint snapshot: both lengths are in world units, flags are original configuration.
typedef struct ForgePhysics2DDistanceJointState
{
    uint32_t struct_size;
    uint32_t flags;
    ForgeEntityHandle first_entity;
    ForgeEntityHandle second_entity;
    double rest_length;
    double current_length;
} ForgePhysics2DDistanceJointState;

/// @brief Create rigid distance or spring constraint; at least one endpoint must be dynamic.
/// @details Outputs are written only on success. OFF builds return UNSUPPORTED.
FORGE_API ForgeResult FORGE_CALL Forge_CreatePhysicsDistanceJoint2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, const ForgePhysics2DDistanceJoint* description,
    ForgePhysicsJointHandle* out_joint);

/// @brief Remove a live constraint; detaching/destroying either body also invalidates the handle.
FORGE_API ForgeResult FORGE_CALL Forge_DestroyPhysicsJoint2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgePhysicsJointHandle joint);

/// @brief Read current solver anchor length without advancing; caller supplies struct_size.
FORGE_API ForgeResult FORGE_CALL Forge_GetPhysicsDistanceJoint2D(
    ForgeEngineHandle engine, ForgeWorldHandle world, ForgePhysicsJointHandle joint,
    ForgePhysics2DDistanceJointState* out_state);

/// @brief ABI 1.4 normalized keyboard (USB HID) and mouse button identifiers.
#define FORGE_INPUT_KEYBOARD ((uint16_t)1)
#define FORGE_INPUT_MOUSE    ((uint16_t)2)
#define FORGE_INPUT_HELD     ((uint32_t)1)
#define FORGE_INPUT_PRESSED  ((uint32_t)2)
#define FORGE_INPUT_RELEASED ((uint32_t)4)

/// @brief Fixed-stride binding; action_id is nonzero, device is FORGE_INPUT_* (keyboard/mouse).
typedef struct ForgeDigitalBinding
{
    uint32_t action_id;
    uint16_t device;
    uint16_t control;
} ForgeDigitalBinding;

/// @brief Replaces a World's digital bindings while unfocused and with no pending events.
/// @details Up to 256 bindings and 64 actions; null is valid only for count zero.
FORGE_API ForgeResult FORGE_CALL Forge_ConfigureDigitalInput(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    const ForgeDigitalBinding* bindings, uint32_t count);

/// @brief Queues an explicit game-window focus transition (0 or 1).
FORGE_API ForgeResult FORGE_CALL Forge_QueueInputFocus(
    ForgeEngineHandle engine, ForgeWorldHandle world, uint8_t focused);

/// @brief Queues a normalized button transition (down 0 or 1); no OS input is captured.
FORGE_API ForgeResult FORGE_CALL Forge_QueueInputButton(
    ForgeEngineHandle engine, ForgeWorldHandle world,
    uint16_t device, uint16_t control, uint8_t down);

/// @brief Reads action flags from the last World update/step; unknown IDs return NOT_FOUND.
FORGE_API ForgeResult FORGE_CALL Forge_GetDigitalAction(
    ForgeEngineHandle engine, ForgeWorldHandle world, uint32_t action_id, uint32_t* out_flags);

/// @brief Pauses or resumes a World without discarding its simulation state.
FORGE_API ForgeResult FORGE_CALL Forge_SetWorldPaused(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    uint8_t paused);

/// @brief Advances exactly one fixed simulation step for controlled stepping and tests.
FORGE_API ForgeResult FORGE_CALL Forge_StepWorld(
    ForgeEngineHandle engine,
    ForgeWorldHandle world);

/// @brief Starts an asynchronous scene load and returns its operation identifier.
FORGE_API ForgeResult FORGE_CALL Forge_LoadScene(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    const ForgeUuid* scene_asset_id,
    uint32_t flags,
    ForgeOperationId* out_operation_id);

/// @brief Starts an asynchronous scene save to a normalized project-relative path.
FORGE_API ForgeResult FORGE_CALL Forge_SaveScene(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    const char* destination_utf8,
    uint32_t destination_length,
    ForgeOperationId* out_operation_id);

/// @brief Creates an entity with a supplied UUID or a host-generated UUID when null.
FORGE_API ForgeResult FORGE_CALL Forge_CreateEntity(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    const ForgeUuid* entity_uuid_or_null,
    ForgeEntityHandle* out_entity);

/// @brief Destroys an entity and invalidates its handle.
FORGE_API ForgeResult FORGE_CALL Forge_DestroyEntity(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity);

/// @brief Returns the persistent UUID associated with an entity handle.
FORGE_API ForgeResult FORGE_CALL Forge_GetEntityUuid(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity,
    ForgeUuid* out_entity_uuid);

/// @brief Reads versioned serialized component data into a caller-owned buffer.
FORGE_API ForgeResult FORGE_CALL Forge_GetComponentData(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity,
    ForgeComponentTypeId component_type_id,
    uint8_t* output_data,
    uint64_t capacity_bytes,
    uint64_t* out_required_bytes);

/// @brief Validates and applies versioned serialized component data.
FORGE_API ForgeResult FORGE_CALL Forge_SetComponentData(
    ForgeEngineHandle engine,
    ForgeWorldHandle world,
    ForgeEntityHandle entity,
    ForgeComponentTypeId component_type_id,
    const uint8_t* input_data,
    uint64_t input_size_bytes);

/// @brief Uploads caller-owned tightly packed RGBA8 pixels into an opaque GPU texture.
FORGE_API ForgeResult FORGE_CALL Forge_CreateTexture2D(
    ForgeEngineHandle engine,
    const ForgeTexture2DDesc* desc,
    const uint8_t* pixels,
    uint64_t pixel_bytes,
    ForgeTextureHandle* out_texture);

/// @brief Releases one GPU texture owned by the Engine renderer.
FORGE_API ForgeResult FORGE_CALL Forge_DestroyTexture2D(
    ForgeEngineHandle engine,
    ForgeTextureHandle texture);

/// @brief Creates the renderer for a caller-owned native window surface.
FORGE_API ForgeResult FORGE_CALL Forge_CreateRenderer(
    ForgeEngineHandle engine,
    const ForgeRenderSurface* surface);

/// @brief Releases the renderer while keeping the Engine session alive.
FORGE_API ForgeResult FORGE_CALL Forge_DestroyRenderer(ForgeEngineHandle engine);

/// @brief Resizes the active renderer backbuffer after the native window changes size.
FORGE_API ForgeResult FORGE_CALL Forge_ResizeRenderer(
    ForgeEngineHandle engine,
    uint32_t width,
    uint32_t height);

/// @brief Copies the selected renderer backend name using a bounded UTF-8 buffer.
FORGE_API ForgeResult FORGE_CALL Forge_GetRendererBackend(
    ForgeEngineHandle engine,
    char* buffer_utf8,
    uint32_t capacity_bytes,
    uint32_t* out_required_bytes);

/// @brief ABI 1.3 centered world-space sprite with straight-alpha RGBA tint.
typedef struct ForgeSpriteDraw
{
    ForgeTextureHandle texture;
    float x, y, width, height, degrees;
    int32_t layer;
    uint32_t rgba;
    uint32_t flags;
} ForgeSpriteDraw;

/// @brief Submits up to 4096 sprites in the active frame. Input is borrowed for this call.
FORGE_API ForgeResult FORGE_CALL Forge_DrawSprites(
    ForgeEngineHandle engine, float camera_x, float camera_y, float zoom,
    const ForgeSpriteDraw* sprites, uint32_t count);

/// @brief ABI 1.12 region command; the legacy ForgeSpriteDraw layout remains unchanged.
typedef struct ForgeSpriteRegionDraw
{
    ForgeSpriteDraw sprite;
    float u0, v0, u1, v1;
} ForgeSpriteRegionDraw;

/// @brief ABI 1.13/1.14 flags accepted only by Forge_DrawSpriteRegions; legacy Forge_DrawSprites still requires zero.
typedef enum ForgeSpriteRegionFlags
{
    FORGE_SPRITE_REGION_FLIP_X = 1,
    FORGE_SPRITE_REGION_FLIP_Y = 2,
    FORGE_SPRITE_REGION_ADDITIVE = 4
} ForgeSpriteRegionFlags;

/// @brief Draws normalized texture sampling regions (constant U/V allowed) in one ordered mixed-region batch.
/// @remarks Uses the same active-frame/thread/4096-command contract as Forge_DrawSprites.
/// Since ABI 1.13, mirroring precedes rotation; ABI 1.14 adds independent additive blending.
FORGE_API ForgeResult FORGE_CALL Forge_DrawSpriteRegions(
    ForgeEngineHandle engine, float camera_x, float camera_y, float zoom,
    const ForgeSpriteRegionDraw* sprites, uint32_t count);

/// @brief ABI 1.15 right-handed Y-up perspective camera, local -Z forward. Flags must be zero.
typedef struct ForgeCamera3D
{
    uint32_t struct_size, flags;
    float eye_x, eye_y, eye_z;
    float target_x, target_y, target_z;
    float up_x, up_y, up_z;
    float vertical_fov_degrees, near_plane, far_plane;
} ForgeCamera3D;

/// @brief ABI 1.15 opaque world-space vertex (RGBA8, alpha exactly 255).
typedef struct ForgeMeshVertex3D
{
    float x, y, z;
    uint32_t rgba;
} ForgeMeshVertex3D;

/// @brief Submits one borrowed indexed 3D triangle batch beneath the 2D screen layer.
/// @remarks Active frame on renderer owner thread, max 65535 vertices and 196608 UInt16 indices.
/// Both counts zero is a no-op; otherwise indices must be in range and count divisible by three.
/// No arrays are retained. The renderer must support the optional mesh shader path.
FORGE_API ForgeResult FORGE_CALL Forge_DrawMeshes3D(
    ForgeEngineHandle engine, const ForgeCamera3D* camera,
    const ForgeMeshVertex3D* vertices, uint32_t vertex_count,
    const uint16_t* indices, uint32_t index_count);

/// @brief Begins an explicit render frame on the graphics API owner thread.
FORGE_API ForgeResult FORGE_CALL Forge_BeginFrame(ForgeEngineHandle engine);

/// @brief Submits the selected world's diagnostic frame on the graphics API owner thread.
FORGE_API ForgeResult FORGE_CALL Forge_RenderFrame(
    ForgeEngineHandle engine,
    ForgeWorldHandle world);

/// @brief Ends the active render frame on the graphics API owner thread.
FORGE_API ForgeResult FORGE_CALL Forge_EndFrame(ForgeEngineHandle engine);

/// @brief Returns the current state and progress of an asynchronous operation.
FORGE_API ForgeResult FORGE_CALL Forge_GetOperationInfo(
    ForgeEngineHandle engine,
    ForgeOperationId operation_id,
    ForgeOperationInfo* out_info);

/// @brief Requests cooperative cancellation of an asynchronous operation.
FORGE_API ForgeResult FORGE_CALL Forge_CancelOperation(
    ForgeEngineHandle engine,
    ForgeOperationId operation_id);

/// @brief Returns a Forge-owned UTF-8 JSON diagnostic report and release token.
FORGE_API ForgeResult FORGE_CALL Forge_GetDiagnosticReport(
    ForgeEngineHandle engine,
    const ForgeUuid* diagnostic_id,
    ForgeBuffer* out_report_utf8_json);

/// @brief Releases a Forge-owned output buffer by its opaque token.
FORGE_API ForgeResult FORGE_CALL Forge_ReleaseBuffer(
    ForgeEngineHandle engine,
    ForgeBufferToken buffer_token);

#ifdef __cplusplus
}
#endif
