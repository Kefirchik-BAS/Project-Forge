#include <forge/abi/forge_abi.h>

#include <cstddef>
#include <iostream>

/// @brief Verifies public ABI 1.0 struct sizes, alignments and field offsets on x64.
/// @return Zero when the C++ compiler observes the catalogued ABI layout.
int main()
{
    static_assert(sizeof(void*) == 8);
    static_assert(sizeof(ForgeResult) == 4);
    static_assert(sizeof(ForgeUuid) == 16 && alignof(ForgeUuid) == 1);
    static_assert(offsetof(ForgeUuid, bytes) == 0);
    static_assert(sizeof(ForgeApiVersion) == 24 && alignof(ForgeApiVersion) == 4);
    static_assert(offsetof(ForgeApiVersion, struct_size) == 0);
    static_assert(offsetof(ForgeApiVersion, abi_major) == 4);
    static_assert(offsetof(ForgeApiVersion, abi_minor) == 8);
    static_assert(offsetof(ForgeApiVersion, engine_major) == 12);
    static_assert(offsetof(ForgeApiVersion, engine_minor) == 16);
    static_assert(offsetof(ForgeApiVersion, engine_patch) == 20);
    static_assert(sizeof(ForgeHostConfig) == 40 && alignof(ForgeHostConfig) == 8);
    static_assert(offsetof(ForgeHostConfig, struct_size) == 0);
    static_assert(offsetof(ForgeHostConfig, flags) == 4);
    static_assert(offsetof(ForgeHostConfig, project_root_utf8) == 8);
    static_assert(offsetof(ForgeHostConfig, project_root_length) == 16);
    static_assert(offsetof(ForgeHostConfig, diagnostics_path_utf8) == 24);
    static_assert(offsetof(ForgeHostConfig, diagnostics_path_length) == 32);
    static_assert(sizeof(ForgeWorldConfig) == 40 && alignof(ForgeWorldConfig) == 8);
    static_assert(offsetof(ForgeWorldConfig, struct_size) == 0);
    static_assert(offsetof(ForgeWorldConfig, world_kind) == 4);
    static_assert(offsetof(ForgeWorldConfig, fixed_delta_seconds) == 8);
    static_assert(offsetof(ForgeWorldConfig, max_substeps) == 16);
    static_assert(offsetof(ForgeWorldConfig, time_scale) == 24);
    static_assert(offsetof(ForgeWorldConfig, flags) == 32);
    static_assert(sizeof(ForgeUpdateResult) == 24 && alignof(ForgeUpdateResult) == 8);
    static_assert(offsetof(ForgeUpdateResult, struct_size) == 0);
    static_assert(offsetof(ForgeUpdateResult, steps_executed) == 4);
    static_assert(offsetof(ForgeUpdateResult, backlog_clamped) == 8);
    static_assert(offsetof(ForgeUpdateResult, reserved) == 9);
    static_assert(offsetof(ForgeUpdateResult, interpolation_alpha) == 16);
    static_assert(sizeof(ForgeOperationInfo) == 36 && alignof(ForgeOperationInfo) == 4);
    static_assert(offsetof(ForgeOperationInfo, struct_size) == 0);
    static_assert(offsetof(ForgeOperationInfo, state) == 4);
    static_assert(offsetof(ForgeOperationInfo, result) == 8);
    static_assert(offsetof(ForgeOperationInfo, cancellable) == 12);
    static_assert(offsetof(ForgeOperationInfo, reserved) == 13);
    static_assert(offsetof(ForgeOperationInfo, progress) == 16);
    static_assert(offsetof(ForgeOperationInfo, diagnostic_id) == 20);
    static_assert(sizeof(ForgeBuffer) == 32 && alignof(ForgeBuffer) == 8);
    static_assert(offsetof(ForgeBuffer, struct_size) == 0);
    static_assert(offsetof(ForgeBuffer, data) == 8);
    static_assert(offsetof(ForgeBuffer, size) == 16);
    static_assert(offsetof(ForgeBuffer, buffer_token) == 24);

    if (FORGE_OK != 0 || FORGE_INVALID_ARGUMENT != 1 || FORGE_INVALID_STATE != 2 ||
        FORGE_INTERNAL_ERROR != 15 || FORGE_ENGINE_STATE_READY != 2 ||
        FORGE_OPERATION_CANCELLED != 5)
    {
        std::cerr << "Native ABI constants do not match the proposed catalog.\n";
        return 1;
    }

    std::cout << "Project Forge Native ABI C++ layout tests: PASS\n";
    return 0;
}
