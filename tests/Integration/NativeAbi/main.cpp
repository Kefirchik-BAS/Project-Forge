#include "forge/abi/forge_api.h"

#include <array>
#include <cstddef>
#include <cstdint>
#include <cstring>
#include <iostream>
#include <string>

/// @brief Verifies ABI version negotiation and the struct-size contract.
bool TestApiVersion()
{
    ForgeApiVersion version{};
    version.struct_size = sizeof(ForgeApiVersion);
    if (Forge_GetApiVersion(&version) != FORGE_OK)
    {
        return false;
    }
    if (version.abi_major != 1 || version.abi_minor != 0
        || version.engine_major != 0 || version.engine_minor != 1)
    {
        return false;
    }

    ForgeApiVersion too_small{};
    too_small.struct_size = 0;
    return Forge_GetApiVersion(&too_small) == FORGE_BUFFER_TOO_SMALL;
}

/// @brief Verifies the thread-local last-error size query and no-partial-copy behavior.
bool TestLastErrorBuffer()
{
    ForgeHostConfig invalid_config{};
    invalid_config.struct_size = sizeof(ForgeHostConfig);
    invalid_config.flags = 1;
    invalid_config.project_root_utf8 = "project";
    invalid_config.project_root_length = 7;

    ForgeEngineHandle handle = 99;
    if (Forge_Initialize(&invalid_config, &handle) != FORGE_INVALID_ARGUMENT || handle != 0)
    {
        return false;
    }

    std::uint64_t required_bytes = 0;
    if (Forge_GetLastError(nullptr, 0, &required_bytes) != FORGE_OK || required_bytes <= 1)
    {
        return false;
    }

    std::array<char, 2> too_small{};
    if (Forge_GetLastError(too_small.data(), too_small.size(), &required_bytes) != FORGE_BUFFER_TOO_SMALL)
    {
        return false;
    }

    std::string message(static_cast<std::size_t>(required_bytes), '\0');
    return Forge_GetLastError(message.data(), message.size(), &required_bytes) == FORGE_OK
        && message.find("flags") != std::string::npos;
}

/// @brief Verifies diagnostic UUID output and the complete Engine session lifecycle contract.
bool TestEngineLifecycle()
{
    ForgeUuid diagnostic_id{};
    if (Forge_GetDiagnosticId(&diagnostic_id) != FORGE_OK)
    {
        return false;
    }

    ForgeHostConfig config{};
    config.struct_size = sizeof(ForgeHostConfig);
    config.project_root_utf8 = "project-root";
    config.project_root_length = 12;

    ForgeEngineHandle engine = 0;
    if (Forge_Initialize(&config, &engine) != FORGE_OK || engine == 0)
    {
        return false;
    }

    std::uint32_t state = 0;
    if (Forge_GetEngineState(engine, &state) != FORGE_OK || state != FORGE_ENGINE_STATE_READY)
    {
        return false;
    }

    ForgeEngineHandle second_engine = 0;
    if (Forge_Initialize(&config, &second_engine) != FORGE_INVALID_STATE || second_engine != 0)
    {
        return false;
    }

    if (Forge_Shutdown(engine) != FORGE_OK)
    {
        return false;
    }
    if (Forge_Shutdown(engine) != FORGE_OK)
    {
        return false;
    }
    if (Forge_GetEngineState(engine, &state) != FORGE_INVALID_STATE)
    {
        return false;
    }
    if (Forge_Shutdown(engine + 1) != FORGE_INVALID_HANDLE)
    {
        return false;
    }

    ForgeApiVersion version{};
    version.struct_size = sizeof(ForgeApiVersion);
    return Forge_GetApiVersion(&version) == FORGE_OK;
}

/// @brief Runs Native ABI contract smoke checks and returns a CI-friendly process result.
int main()
{
    const bool passed = TestApiVersion() && TestLastErrorBuffer() && TestEngineLifecycle();
    std::cout << (passed ? "Native ABI integration tests: PASS\n" : "Native ABI integration tests: FAIL\n");
    return passed ? 0 : 1;
}
