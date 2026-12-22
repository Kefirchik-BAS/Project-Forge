#include <forge/abi/forge_abi.h>

#include <stddef.h>

/// @brief Confirms that the public Native ABI header is valid C11 with x64 layouts.
/// @return Zero when representative C ABI types and constants match their fixed values.
int main(void)
{
    _Static_assert(sizeof(void*) == 8, "Native ABI test target must be x64");
    _Static_assert(sizeof(ForgeResult) == 4, "ForgeResult must remain uint32_t");
    _Static_assert(sizeof(ForgeUuid) == 16 && _Alignof(ForgeUuid) == 1, "ForgeUuid layout changed");
    _Static_assert(sizeof(ForgeApiVersion) == 24 && _Alignof(ForgeApiVersion) == 4,
                   "ForgeApiVersion layout changed");
    _Static_assert(sizeof(ForgeHostConfig) == 40 && _Alignof(ForgeHostConfig) == 8,
                   "ForgeHostConfig layout changed");
    _Static_assert(offsetof(ForgeHostConfig, project_root_utf8) == 8, "Project path offset changed");
    _Static_assert(offsetof(ForgeHostConfig, diagnostics_path_utf8) == 24, "Diagnostics path offset changed");
    _Static_assert(sizeof(ForgeWorldConfig) == 40 && _Alignof(ForgeWorldConfig) == 8,
                   "ForgeWorldConfig layout changed");
    _Static_assert(sizeof(ForgeUpdateResult) == 24 && _Alignof(ForgeUpdateResult) == 8,
                   "ForgeUpdateResult layout changed");
    _Static_assert(sizeof(ForgeOperationInfo) == 36 && _Alignof(ForgeOperationInfo) == 4,
                   "ForgeOperationInfo layout changed");
    _Static_assert(sizeof(ForgeBuffer) == 32 && _Alignof(ForgeBuffer) == 8,
                   "ForgeBuffer layout changed");
    _Static_assert(FORGE_OK == 0, "FORGE_OK value is permanent");
    _Static_assert(FORGE_INVALID_ARGUMENT == 1, "FORGE_INVALID_ARGUMENT value is permanent");
    _Static_assert(FORGE_INVALID_STATE == 2, "FORGE_INVALID_STATE value is permanent");
    _Static_assert(FORGE_INTERNAL_ERROR == 15, "FORGE_INTERNAL_ERROR value is permanent");
    _Static_assert(FORGE_UNSUPPORTED == 16, "FORGE_UNSUPPORTED value is appended");

    ForgeApiVersion version = {0};
    version.struct_size = (uint32_t)sizeof(version);
    if (Forge_GetApiVersion(&version) != FORGE_OK)
    {
        return 1;
    }

    if (version.abi_major != 1 || version.abi_minor != 0 ||
        version.engine_major != 0 || version.engine_minor != 1 || version.engine_patch != 0)
    {
        return 2;
    }

    return 0;
}
