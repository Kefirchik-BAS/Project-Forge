#pragma once

#include <cstdint>

namespace forge::core
{
/// @brief Stable native result categories shared by Core and the C ABI.
enum class Result : std::uint32_t
{
    Ok = 0,
    InvalidArgument = 1,
    InvalidState = 2,
    UnsupportedVersion = 3,
    InvalidHandle = 4,
    NotFound = 5,
    BufferTooSmall = 6,
    PermissionDenied = 7,
    Timeout = 8,
    Cancelled = 9,
    OutOfMemory = 10,
    IoError = 11,
    BackendError = 12,
    ResourceExhausted = 13,
    Conflict = 14,
    InternalError = 15
};
}
