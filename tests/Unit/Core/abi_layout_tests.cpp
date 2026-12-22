#include <forge/abi/forge_abi.h>

#include <cstddef>
#include <iostream>

/// @brief Verifies public ABI 1.0 struct sizes and field offsets on x64.
/// @return Zero when the C++ compiler observes the catalogued ABI layout.
int main()
{
    static_assert(sizeof(ForgeResult) == 4);
    static_assert(sizeof(ForgeUuid) == 16);
    static_assert(sizeof(ForgeApiVersion) == 24);
    static_assert(offsetof(ForgeApiVersion, engine_patch) == 20);
    static_assert(sizeof(ForgeHostConfig) == 40);
    static_assert(offsetof(ForgeHostConfig, project_root_utf8) == 8);
    static_assert(offsetof(ForgeHostConfig, diagnostics_path_utf8) == 24);
    static_assert(sizeof(ForgeWorldConfig) == 40);
    static_assert(offsetof(ForgeWorldConfig, time_scale) == 24);
    static_assert(sizeof(ForgeUpdateResult) == 24);
    static_assert(offsetof(ForgeUpdateResult, interpolation_alpha) == 16);
    static_assert(sizeof(ForgeOperationInfo) == 36);
    static_assert(offsetof(ForgeOperationInfo, diagnostic_id) == 20);
    static_assert(sizeof(ForgeBuffer) == 32);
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
