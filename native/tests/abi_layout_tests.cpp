#include <forge/abi/forge_abi.h>

#include <cstddef>
#include <iostream>

/// @brief Verifies the x64 ABI data layouts against the proposed ABI 1.0 catalog.
/// @return Zero when all fixed-width types and offsets match the expected layout.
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
        FORGE_INTERNAL_ERROR != 15 || FORGE_ENGINE_STATE_READY != 2)
    {
        std::cerr << "Native ABI constant values do not match the catalog.\n";
        return 1;
    }

    std::cout << "Project Forge Native ABI layout tests: PASS\n";
    return 0;
}
