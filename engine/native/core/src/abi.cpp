#include <forge/abi/forge_abi.h>

/// @brief Returns the ABI and engine version without requiring an initialized Engine session.
/// @param out_version Writable version structure whose struct_size is set by the caller.
/// @return FORGE_OK, FORGE_INVALID_ARGUMENT, or FORGE_BUFFER_TOO_SMALL.
extern "C" ForgeResult FORGE_CALL Forge_GetApiVersion(ForgeApiVersion* out_version)
{
    if (out_version == nullptr)
    {
        return FORGE_INVALID_ARGUMENT;
    }

    const uint32_t caller_size = out_version->struct_size;
    if (caller_size < static_cast<uint32_t>(sizeof(ForgeApiVersion)))
    {
        return FORGE_BUFFER_TOO_SMALL;
    }

    const ForgeApiVersion version{
        static_cast<uint32_t>(sizeof(ForgeApiVersion)),
        1,
        0,
        FORGE_ENGINE_VERSION_MAJOR,
        FORGE_ENGINE_VERSION_MINOR,
        FORGE_ENGINE_VERSION_PATCH
    };

    *out_version = version;
    return FORGE_OK;
}
