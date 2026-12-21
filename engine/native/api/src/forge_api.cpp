#include "forge/abi/forge_api.h"

#include "forge/core/engine_core.hpp"

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstring>
#include <memory>
#include <mutex>
#include <new>
#include <random>
#include <string>
#include <string_view>

namespace
{
std::mutex g_session_mutex;
std::unique_ptr<forge::core::EngineCore> g_engine;
std::atomic<std::uint64_t> g_next_handle{1};
ForgeEngineHandle g_engine_handle{};
bool g_session_created{};

thread_local std::string t_last_error;
thread_local ForgeUuid t_diagnostic_id{};

/// @brief Creates a UUID-shaped diagnostic identifier for the calling thread.
ForgeUuid CreateDiagnosticUuid() noexcept
{
    ForgeUuid result{};
    try
    {
        std::random_device random;
        for (std::uint8_t& value : result.bytes)
        {
            value = static_cast<std::uint8_t>(random());
        }
    }
    catch (...)
    {
        const auto seed = static_cast<std::uint64_t>(
            std::chrono::steady_clock::now().time_since_epoch().count());
        for (std::size_t index = 0; index < sizeof(seed); ++index)
        {
            result.bytes[index] = static_cast<std::uint8_t>(seed >> (index * 8));
        }
    }

    result.bytes[6] = static_cast<std::uint8_t>((result.bytes[6] & 0x0FU) | 0x40U);
    result.bytes[8] = static_cast<std::uint8_t>((result.bytes[8] & 0x3FU) | 0x80U);
    return result;
}

/// @brief Stores the calling thread's last error and returns its stable result code.
ForgeResult SetError(const ForgeResult result, const std::string_view message) noexcept
{
    try
    {
        t_last_error.assign(message.substr(0, 4096));
    }
    catch (...)
    {
        t_last_error = "Forge native API error.";
    }
    t_diagnostic_id = CreateDiagnosticUuid();
    return result;
}

/// @brief Checks a bounded byte sequence for valid UTF-8 and rejects embedded NUL bytes.
bool IsValidUtf8(const char* value, const std::uint32_t length) noexcept
{
    if (value == nullptr || length == 0 || length > 32768)
    {
        return false;
    }

    std::uint32_t index = 0;
    while (index < length)
    {
        const auto first = static_cast<std::uint8_t>(value[index]);
        if (first == 0)
        {
            return false;
        }
        if (first <= 0x7FU)
        {
            ++index;
            continue;
        }

        std::uint32_t continuation_count = 0;
        std::uint32_t code_point = 0;
        if ((first & 0xE0U) == 0xC0U)
        {
            continuation_count = 1;
            code_point = first & 0x1FU;
            if (code_point < 2)
            {
                return false;
            }
        }
        else if ((first & 0xF0U) == 0xE0U)
        {
            continuation_count = 2;
            code_point = first & 0x0FU;
        }
        else if ((first & 0xF8U) == 0xF0U)
        {
            continuation_count = 3;
            code_point = first & 0x07U;
        }
        else
        {
            return false;
        }

        if (index + continuation_count >= length)
        {
            return false;
        }

        for (std::uint32_t offset = 1; offset <= continuation_count; ++offset)
        {
            const auto next = static_cast<std::uint8_t>(value[index + offset]);
            if ((next & 0xC0U) != 0x80U)
            {
                return false;
            }
            code_point = (code_point << 6U) | (next & 0x3FU);
        }

        if ((continuation_count == 2 && code_point < 0x800U)
            || (continuation_count == 3 && code_point < 0x10000U)
            || code_point > 0x10FFFFU
            || (code_point >= 0xD800U && code_point <= 0xDFFFU))
        {
            return false;
        }

        index += continuation_count + 1;
    }

    return true;
}

/// @brief Converts a Core result code to the matching public C ABI result value.
ForgeResult ToAbiResult(const forge::core::Result result) noexcept
{
    return static_cast<ForgeResult>(result);
}
}

/// @brief Returns the process-independent ABI and engine version.
ForgeResult FORGE_CALL Forge_GetApiVersion(ForgeApiVersion* out_version)
{
    if (out_version == nullptr)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "out_version must not be null.");
    }
    if (out_version->struct_size < sizeof(ForgeApiVersion))
    {
        return SetError(FORGE_BUFFER_TOO_SMALL, "ForgeApiVersion struct_size is too small.");
    }

    out_version->abi_major = 1;
    out_version->abi_minor = 0;
    out_version->engine_major = 0;
    out_version->engine_minor = 1;
    out_version->engine_patch = 0;
    out_version->struct_size = sizeof(ForgeApiVersion);
    return FORGE_OK;
}

/// @brief Copies the calling thread's last UTF-8 error message using a size-query contract.
ForgeResult FORGE_CALL Forge_GetLastError(
    char* buffer_utf8,
    const std::uint64_t capacity_bytes,
    std::uint64_t* out_required_bytes)
{
    if (out_required_bytes == nullptr)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "out_required_bytes must not be null.");
    }

    const std::uint64_t required_bytes = static_cast<std::uint64_t>(t_last_error.size()) + 1;
    *out_required_bytes = required_bytes;

    if (buffer_utf8 == nullptr)
    {
        return capacity_bytes == 0
            ? FORGE_OK
            : SetError(FORGE_INVALID_ARGUMENT, "A null error buffer requires zero capacity.");
    }
    if (capacity_bytes < required_bytes)
    {
        return FORGE_BUFFER_TOO_SMALL;
    }

    std::memcpy(buffer_utf8, t_last_error.c_str(), static_cast<std::size_t>(required_bytes));
    return FORGE_OK;
}

/// @brief Returns the current thread's diagnostic UUID, or the all-zero UUID when no error exists.
ForgeResult FORGE_CALL Forge_GetDiagnosticId(ForgeUuid* out_diagnostic_id)
{
    if (out_diagnostic_id == nullptr)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "out_diagnostic_id must not be null.");
    }

    *out_diagnostic_id = t_diagnostic_id;
    return FORGE_OK;
}

/// @brief Validates the host configuration and creates the process's single Engine Core session.
ForgeResult FORGE_CALL Forge_Initialize(
    const ForgeHostConfig* config,
    ForgeEngineHandle* out_engine)
{
    if (out_engine == nullptr)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "out_engine must not be null.");
    }
    *out_engine = 0;

    if (config == nullptr)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "config must not be null.");
    }
    if (config->struct_size < sizeof(ForgeHostConfig))
    {
        return SetError(FORGE_BUFFER_TOO_SMALL, "ForgeHostConfig struct_size is too small.");
    }
    if (config->flags != 0)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "Unknown ForgeHostConfig flags are not supported in ABI 1.0.");
    }
    if (!IsValidUtf8(config->project_root_utf8, config->project_root_length))
    {
        return SetError(FORGE_INVALID_ARGUMENT, "project_root_utf8 must be a non-empty valid UTF-8 path.");
    }
    if ((config->diagnostics_path_utf8 == nullptr && config->diagnostics_path_length != 0)
        || (config->diagnostics_path_utf8 != nullptr
            && !IsValidUtf8(config->diagnostics_path_utf8, config->diagnostics_path_length)))
    {
        return SetError(FORGE_INVALID_ARGUMENT, "diagnostics path pointer and length are invalid.");
    }

    try
    {
        std::scoped_lock lock{g_session_mutex};
        if (g_session_created)
        {
            return SetError(FORGE_INVALID_STATE, "Only one Engine session is allowed per process.");
        }

        forge::core::EngineConfig core_config{
            std::string{config->project_root_utf8, config->project_root_length},
            config->diagnostics_path_utf8 == nullptr
                ? std::string{}
                : std::string{config->diagnostics_path_utf8, config->diagnostics_path_length},
            0
        };

        auto engine = std::make_unique<forge::core::EngineCore>();
        const forge::core::Result initialize_result = engine->Initialize(core_config);
        if (initialize_result != forge::core::Result::Ok)
        {
            return SetError(ToAbiResult(initialize_result), "Engine Core initialization failed.");
        }

        const ForgeEngineHandle handle = g_next_handle.fetch_add(1);
        if (handle == 0)
        {
            static_cast<void>(engine->Shutdown());
            return SetError(FORGE_RESOURCE_EXHAUSTED, "Engine handle space is exhausted.");
        }

        g_engine = std::move(engine);
        g_engine_handle = handle;
        g_session_created = true;
        *out_engine = handle;
        return FORGE_OK;
    }
    catch (const std::bad_alloc&)
    {
        return SetError(FORGE_OUT_OF_MEMORY, "Insufficient memory while creating Engine Core.");
    }
    catch (...)
    {
        return SetError(FORGE_INTERNAL_ERROR, "Unexpected exception while creating Engine Core.");
    }
}

/// @brief Shuts down the active Engine session; repeated shutdown for the same handle is idempotent.
ForgeResult FORGE_CALL Forge_Shutdown(const ForgeEngineHandle engine)
{
    try
    {
        std::scoped_lock lock{g_session_mutex};
        if (g_engine == nullptr || engine == 0 || engine != g_engine_handle)
        {
            return SetError(FORGE_INVALID_HANDLE, "Engine handle is invalid.");
        }
        if (g_engine->State() == forge::core::EngineState::Shutdown)
        {
            return FORGE_OK;
        }

        const forge::core::Result result = g_engine->Shutdown();
        if (result != forge::core::Result::Ok)
        {
            return SetError(ToAbiResult(result), "Engine Core shutdown failed.");
        }
        return FORGE_OK;
    }
    catch (...)
    {
        return SetError(FORGE_INTERNAL_ERROR, "Unexpected exception while shutting down Engine Core.");
    }
}

/// @brief Returns the active Engine session state and rejects stale or post-shutdown queries.
ForgeResult FORGE_CALL Forge_GetEngineState(
    const ForgeEngineHandle engine,
    std::uint32_t* out_state)
{
    if (out_state == nullptr)
    {
        return SetError(FORGE_INVALID_ARGUMENT, "out_state must not be null.");
    }
    *out_state = 0;

    try
    {
        std::scoped_lock lock{g_session_mutex};
        if (g_engine == nullptr || engine == 0 || engine != g_engine_handle)
        {
            return SetError(FORGE_INVALID_HANDLE, "Engine handle is invalid.");
        }

        const forge::core::EngineState state = g_engine->State();
        if (state == forge::core::EngineState::Shutdown)
        {
            return SetError(FORGE_INVALID_STATE, "Engine session has already shut down.");
        }

        *out_state = static_cast<std::uint32_t>(state);
        return FORGE_OK;
    }
    catch (...)
    {
        return SetError(FORGE_INTERNAL_ERROR, "Unable to query Engine Core state.");
    }
}
