#ifndef FORGE_ABI_FORGE_API_H
#define FORGE_ABI_FORGE_API_H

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

typedef uint32_t ForgeResult;
typedef uint64_t ForgeEngineHandle;

#define FORGE_OK ((ForgeResult)0)
#define FORGE_INVALID_ARGUMENT ((ForgeResult)1)
#define FORGE_INVALID_STATE ((ForgeResult)2)
#define FORGE_UNSUPPORTED_VERSION ((ForgeResult)3)
#define FORGE_INVALID_HANDLE ((ForgeResult)4)
#define FORGE_NOT_FOUND ((ForgeResult)5)
#define FORGE_BUFFER_TOO_SMALL ((ForgeResult)6)
#define FORGE_PERMISSION_DENIED ((ForgeResult)7)
#define FORGE_TIMEOUT ((ForgeResult)8)
#define FORGE_CANCELLED ((ForgeResult)9)
#define FORGE_OUT_OF_MEMORY ((ForgeResult)10)
#define FORGE_IO_ERROR ((ForgeResult)11)
#define FORGE_BACKEND_ERROR ((ForgeResult)12)
#define FORGE_RESOURCE_EXHAUSTED ((ForgeResult)13)
#define FORGE_CONFLICT ((ForgeResult)14)
#define FORGE_INTERNAL_ERROR ((ForgeResult)15)

#define FORGE_ENGINE_STATE_INITIALIZING ((uint32_t)1)
#define FORGE_ENGINE_STATE_READY ((uint32_t)2)
#define FORGE_ENGINE_STATE_SHUTTING_DOWN ((uint32_t)3)
#define FORGE_ENGINE_STATE_SHUTDOWN ((uint32_t)4)
#define FORGE_ENGINE_STATE_FAILED ((uint32_t)5)

typedef struct ForgeUuid
{
    uint8_t bytes[16];
} ForgeUuid;

typedef struct ForgeApiVersion
{
    uint32_t struct_size;
    uint32_t abi_major;
    uint32_t abi_minor;
    uint32_t engine_major;
    uint32_t engine_minor;
    uint32_t engine_patch;
} ForgeApiVersion;

typedef struct ForgeHostConfig
{
    uint32_t struct_size;
    uint32_t flags;
    const char* project_root_utf8;
    uint32_t project_root_length;
    const char* diagnostics_path_utf8;
    uint32_t diagnostics_path_length;
} ForgeHostConfig;

/* M2 exports the version, diagnostics and lifecycle subset; remaining catalogued APIs follow in later milestones. */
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

#ifdef __cplusplus
}
#endif

#endif
