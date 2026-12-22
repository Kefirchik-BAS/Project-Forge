#pragma once

#include <forge/abi/forge_abi.h>
#include <forge/core/error.hpp>

namespace forge::core
{
    /// @brief Maps an internal Core error category to the stable Native ABI result code.
    /// @param code Internal error category to translate at the C ABI boundary.
    /// @return The matching ForgeResult; unknown values are contained as FORGE_INTERNAL_ERROR.
    [[nodiscard]] constexpr ForgeResult to_abi_result(const ErrorCode code) noexcept
    {
        switch (code)
        {
            case ErrorCode::InvalidArgument:
                return FORGE_INVALID_ARGUMENT;
            case ErrorCode::InvalidState:
            case ErrorCode::DependencyFailed:
                return FORGE_INVALID_STATE;
            case ErrorCode::AlreadyExists:
                return FORGE_CONFLICT;
            case ErrorCode::NotFound:
                return FORGE_NOT_FOUND;
            case ErrorCode::OutOfMemory:
                return FORGE_OUT_OF_MEMORY;
            case ErrorCode::IoError:
                return FORGE_IO_ERROR;
            case ErrorCode::Cancelled:
                return FORGE_CANCELLED;
            case ErrorCode::Timeout:
                return FORGE_TIMEOUT;
            case ErrorCode::Unsupported:
                return FORGE_UNSUPPORTED;
            case ErrorCode::QueueFull:
            case ErrorCode::ResourceExhausted:
                return FORGE_RESOURCE_EXHAUSTED;
            case ErrorCode::InternalError:
                return FORGE_INTERNAL_ERROR;
            default:
                return FORGE_INTERNAL_ERROR;
        }
    }
}
