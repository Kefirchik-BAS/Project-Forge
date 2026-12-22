#include <forge/abi/forge_abi.h>

#include <array>
#include <cstdint>
#include <cstring>
#include <iostream>
#include <thread>
#include <vector>

/// @brief Verifies version discovery, diagnostics and forward-compatible output semantics.
/// @return Zero when the process-independent ABI queries follow their contracts.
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

    uint64_t required_bytes = 0;
    if (Forge_GetLastError(nullptr, 0, &required_bytes) != FORGE_BUFFER_TOO_SMALL ||
        required_bytes <= 1)
    {
        std::cerr << "Forge_GetLastError size query did not report the required UTF-8 bytes.\n";
        return 6;
    }

    std::vector<char> message(static_cast<std::size_t>(required_bytes), '\0');
    if (Forge_GetLastError(message.data(), required_bytes, &required_bytes) != FORGE_OK ||
        std::strstr(message.data(), "Forge_GetApiVersion") == nullptr)
    {
        std::cerr << "Forge_GetLastError did not return the calling thread's last error.\n";
        return 7;
    }

    std::array<char, 1> undersized_message{'X'};
    if (Forge_GetLastError(undersized_message.data(), undersized_message.size(), &required_bytes) !=
            FORGE_BUFFER_TOO_SMALL ||
        undersized_message[0] != '\0')
    {
        std::cerr << "Forge_GetLastError did not safely terminate an undersized output buffer.\n";
        return 8;
    }

    ForgeUuid diagnostic_id{};
    if (Forge_GetDiagnosticId(&diagnostic_id) != FORGE_OK ||
        (diagnostic_id.bytes[6] >> 4U) != 7U ||
        (diagnostic_id.bytes[8] >> 6U) != 2U)
    {
        std::cerr << "Forge_GetDiagnosticId did not return an RFC 9562 UUIDv7.\n";
        return 9;
    }

    std::array<uint8_t, 16> second_id{};
    if (Forge_GetDiagnosticId(reinterpret_cast<ForgeUuid*>(second_id.data())) != FORGE_OK ||
        std::memcmp(diagnostic_id.bytes, second_id.data(), sizeof(diagnostic_id.bytes)) != 0)
    {
        std::cerr << "Repeated diagnostic ID queries must return the same thread-local identifier.\n";
        return 10;
    }

    ForgeResult other_thread_result = FORGE_INTERNAL_ERROR;
    std::thread other_thread([&other_thread_result]() {
        ForgeUuid other_thread_id{};
        other_thread_result = Forge_GetDiagnosticId(&other_thread_id);
    });
    other_thread.join();
    if (other_thread_result != FORGE_NOT_FOUND)
    {
        std::cerr << "Diagnostic state must be isolated between calling threads.\n";
        return 11;
    }

    std::cout << "Project Forge Native ABI version and diagnostics tests: PASS\n";
    return 0;
}
