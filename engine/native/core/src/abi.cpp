#include <forge/abi/forge_abi.h>
#include <forge/core/uuid.hpp>

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cstring>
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

    /// @brief Converts the Core UUIDv7 value into the fixed-width public ABI representation.
    /// @return A UUIDv7 correlation identifier; it is not an authentication token.
    ForgeUuid make_diagnostic_id() noexcept
    {
        ForgeUuid identifier{};
        const forge::core::Uuid generated = forge::core::Uuid::generate_v7();
        std::copy(generated.bytes().begin(), generated.bytes().end(), identifier.bytes);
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
