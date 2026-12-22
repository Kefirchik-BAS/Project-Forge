#pragma once

#include <stdint.h>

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

/// @brief Fixed-width result code shared by native and managed callers.
typedef uint32_t ForgeResult;
typedef uint64_t ForgeEngineHandle;
typedef uint64_t ForgeWorldHandle;
typedef uint64_t ForgeEntityHandle;
typedef uint64_t ForgeOperationId;
typedef uint64_t ForgeComponentTypeId;
typedef uint64_t ForgeBufferToken;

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
#define FORGE_OUT_OF_MEMORY             ((ForgeResult)10)
#define FORGE_IO_ERROR                 ((ForgeResult)11)
#define FORGE_BACKEND_ERROR            ((ForgeResult)12)
#define FORGE_RESOURCE_EXHAUSTED       ((ForgeResult)13)
#define FORGE_CONFLICT                 ((ForgeResult)14)
#define FORGE_INTERNAL_ERROR           ((ForgeResult)15)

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

#ifdef __cplusplus
}
#endif
