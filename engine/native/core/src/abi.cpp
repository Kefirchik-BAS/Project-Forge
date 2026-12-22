#include <forge/abi/forge_abi.h>

#include <array>
#include <cstddef>
#include <cstdint>
#include <atomic>
#include <chrono>
#include <cstring>
#include <random>
#include <string>
#include <string_view>

namespace
{
    /// @brief Stores the last ABI error independently for each calling thread.
    struct ThreadDiagnosticState
    {
        std::string message;
        ForgeUuid diagnostic_id{};
        bool has_error{false};
    };

    thread_local ThreadDiagnosticState thread_diagnostic_state;

    /// @brief Seeds the process-local diagnostic sequence without making it a security token.
    /// @return A process-varying initial sequence value.
    std::uint64_t initial_diagnostic_sequence() noexcept
    {
        try
        {
            std::random_device random;
            return (static_cast<std::uint64_t>(random()) << 32U) |
                   static_cast<std::uint64_t>(random());
        }
        catch (...)
        {
            return static_cast<std::uint64_t>(
                std::chrono::steady_clock::now().time_since_epoch().count());
        }
    }

    std::atomic<std::uint64_t> next_diagnostic_sequence{initial_diagnostic_sequence()};

    /// @brief Creates a time-ordered RFC 9562 UUIDv7 correlation identifier.
    /// @return A unique-in-process diagnostic identifier; it is not an authentication token.
    ForgeUuid make_diagnostic_id() noexcept
    {
        ForgeUuid identifier{};
        const auto timestamp = std::chrono::duration_cast<std::chrono::milliseconds>(
            std::chrono::system_clock::now().time_since_epoch()).count();
        const std::uint64_t timestamp_ms = timestamp < 0
            ? 0
            : static_cast<std::uint64_t>(timestamp) & 0x0000FFFFFFFFFFFFULL;
        const std::uint64_t sequence = next_diagnostic_sequence.fetch_add(
            1, std::memory_order_relaxed);

        for (std::size_t index = 0; index < 6; ++index)
        {
            identifier.bytes[5 - index] = static_cast<std::uint8_t>(
                timestamp_ms >> (index * 8U));
        }

        // UUIDv7 uses 12 rand_a bits and 62 rand_b bits after the 48-bit timestamp.
        // A monotonic process sequence fills the lower 64 bits for correlation uniqueness.
        identifier.bytes[6] = static_cast<std::uint8_t>(0x70U | ((sequence >> 60U) & 0x0FU));
        identifier.bytes[7] = static_cast<std::uint8_t>(sequence >> 52U);
        identifier.bytes[8] = 0x80U;
        identifier.bytes[9] = static_cast<std::uint8_t>((sequence >> 48U) & 0x0FU);
        identifier.bytes[10] = static_cast<std::uint8_t>(sequence >> 40U);
        identifier.bytes[11] = static_cast<std::uint8_t>(sequence >> 32U);
        identifier.bytes[12] = static_cast<std::uint8_t>(sequence >> 24U);
        identifier.bytes[13] = static_cast<std::uint8_t>(sequence >> 16U);
        identifier.bytes[14] = static_cast<std::uint8_t>(sequence >> 8U);
        identifier.bytes[15] = static_cast<std::uint8_t>(sequence);
        return identifier;
    }

    /// @brief Records a safe diagnostic message and identifier for the current thread.
    /// @param message Constant, non-sensitive diagnostic text describing the latest ABI failure.
    void set_thread_error(const std::string_view message) noexcept
    {
        try
        {
            thread_diagnostic_state.message.assign(message);
        }
        catch (...)
        {
            thread_diagnostic_state.message.clear();
        }

        thread_diagnostic_state.diagnostic_id = make_diagnostic_id();
        thread_diagnostic_state.has_error = true;
    }
}

/// @brief Returns the ABI and engine version without requiring an initialized Engine session.
/// @param out_version Writable version structure whose struct_size is set by the caller.
/// @return FORGE_OK, FORGE_INVALID_ARGUMENT, or FORGE_BUFFER_TOO_SMALL.
extern "C" ForgeResult FORGE_CALL Forge_GetApiVersion(ForgeApiVersion* out_version)
{
    if (out_version == nullptr)
    {
        set_thread_error("Forge_GetApiVersion: out_version is null.");
        return FORGE_INVALID_ARGUMENT;
    }

    const uint32_t caller_size = out_version->struct_size;
    if (caller_size < static_cast<uint32_t>(sizeof(ForgeApiVersion)))
    {
        set_thread_error("Forge_GetApiVersion: output structure is smaller than ForgeApiVersion.");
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

/// @brief Copies the calling thread's last error text into a caller-owned UTF-8 buffer.
/// @param buffer_utf8 Output buffer, or null only for a zero-capacity size query.
/// @param capacity_bytes Capacity of the output buffer in bytes.
/// @param out_required_bytes Receives the required size including the trailing NUL.
/// @return FORGE_OK, FORGE_BUFFER_TOO_SMALL, or FORGE_INVALID_ARGUMENT.
extern "C" ForgeResult FORGE_CALL Forge_GetLastError(
    char* buffer_utf8,
    const uint64_t capacity_bytes,
    uint64_t* out_required_bytes)
{
    if (out_required_bytes == nullptr)
    {
        set_thread_error("Forge_GetLastError: out_required_bytes is null.");
        return FORGE_INVALID_ARGUMENT;
    }

    if (buffer_utf8 == nullptr && capacity_bytes != 0)
    {
        set_thread_error("Forge_GetLastError: a null buffer requires zero capacity.");
        return FORGE_INVALID_ARGUMENT;
    }

    const std::uint64_t required_bytes =
        static_cast<std::uint64_t>(thread_diagnostic_state.message.size()) + 1U;
    *out_required_bytes = required_bytes;

    if (buffer_utf8 == nullptr || capacity_bytes < required_bytes)
    {
        if (buffer_utf8 != nullptr && capacity_bytes > 0)
        {
            buffer_utf8[0] = '\0';
        }

        // A size query or small caller buffer is expected and must not replace the stored error.
        return FORGE_BUFFER_TOO_SMALL;
    }

    std::memcpy(
        buffer_utf8,
        thread_diagnostic_state.message.c_str(),
        static_cast<std::size_t>(required_bytes));
    return FORGE_OK;
}

/// @brief Returns the diagnostic UUID associated with the calling thread's last error.
/// @param out_diagnostic_id Receives the RFC 9562 UUID associated with the latest ABI failure.
/// @return FORGE_OK, FORGE_NOT_FOUND when no error exists, or FORGE_INVALID_ARGUMENT.
extern "C" ForgeResult FORGE_CALL Forge_GetDiagnosticId(ForgeUuid* out_diagnostic_id)
{
    if (out_diagnostic_id == nullptr)
    {
        set_thread_error("Forge_GetDiagnosticId: out_diagnostic_id is null.");
        return FORGE_INVALID_ARGUMENT;
    }

    if (!thread_diagnostic_state.has_error)
    {
        return FORGE_NOT_FOUND;
    }

    *out_diagnostic_id = thread_diagnostic_state.diagnostic_id;
    return FORGE_OK;
}
