#include <forge/abi/forge_abi.h>

#include <cstdint>
#include <iostream>

/// @brief Verifies version discovery, output-size validation and forward-compatible writes.
/// @return Zero when the process-independent ABI version query follows its contract.
int main()
{
    ForgeApiVersion version{};
    version.struct_size = static_cast<uint32_t>(sizeof(version));

    if (Forge_GetApiVersion(&version) != FORGE_OK)
    {
        std::cerr << "Forge_GetApiVersion rejected a correctly sized output structure.\n";
        return 1;
    }

    if (version.struct_size != sizeof(ForgeApiVersion) ||
        version.abi_major != 1 || version.abi_minor != 0 ||
        version.engine_major != 0 || version.engine_minor != 1 || version.engine_patch != 0)
    {
        std::cerr << "Forge_GetApiVersion returned unexpected version fields.\n";
        return 2;
    }

    ForgeApiVersion undersized{};
    undersized.struct_size = static_cast<uint32_t>(sizeof(uint32_t));
    undersized.abi_major = 77;
    if (Forge_GetApiVersion(&undersized) != FORGE_BUFFER_TOO_SMALL || undersized.abi_major != 77)
    {
        std::cerr << "Forge_GetApiVersion must reject undersized output without modifying it.\n";
        return 3;
    }

    struct ExtendedApiVersion
    {
        ForgeApiVersion version;
        uint32_t extension_sentinel;
    };

    ExtendedApiVersion extended{};
    extended.version.struct_size = static_cast<uint32_t>(sizeof(extended));
    extended.extension_sentinel = 0xA5A5A5A5U;
    if (Forge_GetApiVersion(&extended.version) != FORGE_OK ||
        extended.extension_sentinel != 0xA5A5A5A5U)
    {
        std::cerr << "Forge_GetApiVersion overwrote caller-owned trailing extension data.\n";
        return 4;
    }

    if (Forge_GetApiVersion(nullptr) != FORGE_INVALID_ARGUMENT)
    {
        std::cerr << "Forge_GetApiVersion must reject a null output pointer.\n";
        return 5;
    }

    std::cout << "Project Forge Native ABI version tests: PASS\n";
    return 0;
}
