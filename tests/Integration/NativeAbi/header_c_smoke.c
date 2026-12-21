#include "forge/abi/forge_api.h"

/// @brief Provides a compile-only C translation unit proving the public ABI header is valid C.
ForgeResult Forge_CHeaderCompileSmoke(void)
{
    return FORGE_OK;
}
