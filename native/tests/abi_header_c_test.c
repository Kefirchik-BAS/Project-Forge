#include <forge/abi/forge_abi.h>

/// @brief Confirms the public ABI header is consumable by a C11 compiler.
/// @return Zero when representative C ABI types and constants have expected values.
int main(void)
{
    _Static_assert(sizeof(ForgeResult) == 4, "ForgeResult must remain uint32_t");
    _Static_assert(sizeof(ForgeUuid) == 16, "ForgeUuid must remain 16 bytes");
    _Static_assert(sizeof(ForgeApiVersion) == 24, "ForgeApiVersion layout changed");
    _Static_assert(FORGE_OK == 0, "FORGE_OK value is permanent");
    _Static_assert(FORGE_INTERNAL_ERROR == 15, "FORGE_INTERNAL_ERROR value is permanent");

    return 0;
}
